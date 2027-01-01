using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Godot;
using Urman.Core.Capabilities;
using Urman.Core.Capabilities.OldPc;
using Urman.Core.Contracts;
using Urman.Core.Determinism;
using Urman.Core.Narrative;
using Urman.Core.Persistence;
using Urman.Core.Quests;
using Urman.Core.Runtime;
using Urman.Core.World;

namespace Urman.Godot;

public partial class RuntimeBridge : Node
{
    private const string OldPcInstanceId = "urman.oldpc:instance/archive-hub";
    private const string WorldPropsStateKey = "world.props";
    private const string WorldPropsClaimScope = "act1-exploration";

    [Export]
    public string CurrentZoneId { get; set; } = "village_day";

    [Export]
    public string CurrentSpawnPointId { get; set; } = "arrival";

    [Export]
    public string CampaignResourcePath { get; set; } = CompiledCampaignRepository.ResourcePath;

    private RuntimeKernel? _kernel;
    internal RuntimeKernel? SessionIdentity => _loadingSlot || NeedsPhysicalRecovery ? null : _kernel;
    // Identity only: physical projections cannot dispatch through this handle.
    internal object? ProjectionSessionIdentity => _kernel;
    private CapabilityHost? _capabilities;
    private QuestCapabilitySessionOrchestrator? _questCapabilities;
    private LogicalClock _clock = new();
    private OwnerRngStreams _rngStreams = new(0x55524d41);
    private DeterministicScheduler _scheduler = new();
    private AtomicSaveGameStore? _saveStore;
    private AtomicSaveGameStore? _debugSaveStore;
    private AtomicSaveGameStore? _incompatiblePhotoWorldSaveStore;
    public bool IsDebugSession { get; private set; }
    private AtomicSaveGameStore? SessionSaveStore => IsDebugSession ? _debugSaveStore : _saveStore;
    private CompiledCampaignRepository _content = null!;
    private QuestRuntimeCoordinator _questCoordinator = null!;
    private long _interactionSequence;
    private double _playTimeSeconds;
    private ulong _loadingTimeSampleUsec;
    private double _loadingSecondsSinceProcess;

    // A modal reader is part of play. Only these actual lifecycle states stop
    // new accrual; the accumulated value restored from older saves is retained.
    [Flags]
    internal enum PlayTimeBlock
    {
        None = 0, NotReady = 1, Loading = 2, MainMenu = 4, Pause = 8,
        Settings = 16, Unfocused = 32, Ending = 64, Intro = 128
    }

    internal double PlayTimeSeconds => _playTimeSeconds;
    internal event Action<string>? PlayTimeBoundary;
    private bool _checkpointAfterLadder;
    private bool _runtimeStateNotificationQueued;
    private AudioCueUi? _audioCueUi;
    private object? _rinatInterventionPendingSession;
    private object? _rinatInterventionAuthorizedSession;
    private long _rinatPresentationGeneration;

    /// <summary>
    /// Presentation-only invalidation for physical interaction targets. The
    /// kernel remains the sole state owner; consumers only learn that their
    /// cached availability should be refreshed on the main thread.
    /// </summary>
    public event Action? RuntimeStateChanged;
    internal event Action<bool?>? SaveFeedback;

    // Called while the campaign scene is still detached. A failure propagates
    // to the startup screen before any child can open a store or start a session.
    internal void PrepareFullGameCampaign()
    {
        var content = CompiledCampaignRepository.Load(CampaignResourcePath, requireFullGame: true);
        content.RequireScene(content.Entrypoint);
        _content = content;
    }

    public override void _Ready()
    {
        _content ??= CompiledCampaignRepository.Load(CampaignResourcePath);
        AddToGroup("runtime_bridge");
        _questCoordinator = new QuestRuntimeCoordinator(_content);
        var playerSaveRoot = ProjectSettings.GlobalizePath("user://savegames");
        var debugSaveRoot = ProjectSettings.GlobalizePath("user://debug-savegames");
        if (_content.PhotoWorldNamespaceId == PhotoWorldState.NamespaceId)
        {
            _incompatiblePhotoWorldSaveStore = new AtomicSaveGameStore(playerSaveRoot);
            _saveStore = CreateCampaignSaveStore(Path.Combine(playerSaveRoot, PhotoWorldState.NamespaceId));
            _debugSaveStore = CreateCampaignSaveStore(Path.Combine(debugSaveRoot, PhotoWorldState.NamespaceId));
        }
        else
        {
            _saveStore = CreateCampaignSaveStore(playerSaveRoot);
            _debugSaveStore = CreateCampaignSaveStore(debugSaveRoot);
        }
        CreateNewSession();
        if (_content.HasPhotoWorlds)
        {
            _photoWorldBootstrapCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _loadPreparing = true;
            _loadingTimeSampleUsec = Time.GetTicksUsec();
        }
        else _ = InitializeEntrypointAsync();
        CallDeferred(nameof(AttachAudioCueUi));
        CallDeferred(nameof(AttachExplorationFeedback));
    }

    public override void _Process(double delta)
    {
        ProcessPhotoSafeNodeObservation(delta);
        SampleLoadingTime();
        if (CapturePlayTimeBlocks() == PlayTimeBlock.None)
            _playTimeSeconds += Math.Max(0, delta - _loadingSecondsSinceProcess);
        _loadingSecondsSinceProcess = 0;
        if (_checkpointAfterLadder && !_loadingSlot && !_checkpointBusy
            && FindPlayer() is { IsClimbingLadder: false } player && player.IsOnFloor())
        {
            _checkpointAfterLadder = false;
            _ = SaveCheckpointAsync(force: true);
        }
    }

    internal PlayTimeBlock CapturePlayTimeBlocks()
    {
        var blocks = PlayTimeBlock.None;
        if (_kernel is null || FindPlayer() is null || NeedsPhysicalRecovery || InitialMenuAwaitingWorld) blocks |= PlayTimeBlock.NotReady;
        if (_loadingSlot || _loadPreparing || _photoVisitCompletion is not null || _prologueArrivalLoading) blocks |= PlayTimeBlock.Loading;
        var demo = GetParent()?.GetParent() as Act1DemoRoot;
        if (demo?.MainMenuVisible == true || (demo is null && HasActiveMainMenu()))
            blocks |= PlayTimeBlock.MainMenu;
        if (demo?.DemoEnded == true) blocks |= PlayTimeBlock.Ending;
        if (demo?.IntroVisible == true) blocks |= PlayTimeBlock.Intro;
        if (GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true })
            blocks |= PlayTimeBlock.Pause;
        if (GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true })
            blocks |= PlayTimeBlock.Settings;
        if (!DisplayServer.WindowIsFocused() && !ProtectedBackgroundInputReplay) blocks |= PlayTimeBlock.Unfocused;
        return blocks;
    }

    private void SampleLoadingTime()
    {
        if (!_loadingSlot && !_loadPreparing && _photoVisitCompletion is null && !_prologueArrivalLoading) return;
        var now = Time.GetTicksUsec();
        _loadingSecondsSinceProcess += (now - _loadingTimeSampleUsec) / 1_000_000.0;
        _loadingTimeSampleUsec = now;
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (FindPlayer()?.ModalOpen != false) return;
        if (inputEvent.IsActionPressed("quick_save"))
        {
            QuickSave();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed("quick_load"))
        {
            QuickLoad();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _ExitTree()
    {
        _photoWorldBootstrapCompletion?.TrySetResult(false);
        CancelQueuedForcedCheckpoint();
        if (_audioCueUi is not null) _audioCueUi.CueStarted -= OnAudioCueStarted;
        _audioCueUi = null;
        _runtimeStateNotificationQueued = false;
        RuntimeStateChanged = null;
        PlayTimeBoundary = null;
        _questCapabilities = null;
        _capabilities?.Dispose();
        _capabilities = null;
        _kernel?.Dispose();
        _kernel = null;
    }

    public async void QuickSave()
    {
        _ = await SaveSlotAsync("quick");
    }

    private void AttachExplorationFeedback() => AddChild(new ExplorationFeedbackUi { Name = "ExplorationFeedback" });

    public async Task<bool> SaveSlotAsync(string slot, CancellationToken cancellationToken = default)
    {
        // Capture the store with this session before awaiting disk I/O. A menu
        // transition must never redirect an in-flight debug save into player slots.
        var store = SessionSaveStore;
        if (_loadingSlot || _loadPreparing || InitialMenuAwaitingWorld || NeedsPhysicalRecovery
            || _kernel is null || _capabilities is null || store is null || FindPlayer() is not { } player)
        {
            GD.PushWarning("Quick save is unavailable before the runtime and player are ready.");
            return false;
        }

        if (player.SaveBlockReason is { } reason)
        {
            player.NotifyTraversal(reason);
            return false;
        }

        var saved = false;
        SaveFeedback?.Invoke(null);
        try
        {
            var session = _kernel;
            var routeOwner = GetTree().GetFirstNodeInGroup("zone_manager") as Main;
            bool PhotoRouteAwaitingPlacement() => _content.HasPhotoWorlds
                && routeOwner is { EnableFullGamePhotoWorldRouting: true }
                && routeOwner.PhotoRouteAwaitingPlacement(session, ActiveSceneId);

            // Authored scene changes commit before Main's deferred placement.
            // Save the destination's actual pose, including the bank and the house.
            if (PhotoRouteAwaitingPlacement())
            {
                var tree = GetTree();
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                if (ReferenceEquals(session, _kernel) && !_loadingSlot && !_loadPreparing && PhotoRouteAwaitingPlacement())
                    await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }
            if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing || PhotoRouteAwaitingPlacement())
                return false;
            if (GetTree().GetFirstNodeInGroup("vehicle_fleet") is VehicleFleet fleet
                && !await fleet.FlushForSaveAsync()) return false;
            if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
            if (GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld world
                && !await world.FlushFacilitiesForSaveAsync()) return false;
            if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
            if (AlsuStreetWalkPresentation.SessionOwner(GetTree()) is { } companion
                && !await companion.FlushForSaveAsync()) return false;
            if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing || PhotoRouteAwaitingPlacement())
                return false;
            cancellationToken.ThrowIfCancellationRequested();
            var save = CaptureSessionSave(player);
            await store.SaveAsync(slot, save, cancellationToken, prepareForLoad: PreparePhotoWorldSave);
            saved = true;
            GD.Print($"SaveGameV3 written to {store.SlotPath(slot)}");
            return true;
        }
        catch (Exception exception)
        {
            GD.PushError($"SaveGameV3 write failed: {exception.Message}");
            return false;
        }
        finally { SaveFeedback?.Invoke(saved); }
    }

    private SaveGameV3 CaptureSessionSave(FirstPersonController player)
    {
        if (InitialMenuAwaitingWorld || _kernel is null || _capabilities is null)
            throw new InvalidOperationException("The runtime session is not ready for a snapshot.");
        var runtime = _kernel.CaptureSnapshot();
        if (_content.HasPhotoWorlds)
            PhotoWorldState.ValidateCurrentSnapshot(
                runtime.State, _content.CampaignId, _content.CampaignExactVersion, requireNamespace: true);
        var playerTransform = player.CapturePortableTransform();
        if (_content.HasPhotoWorlds
            && GetTree().GetFirstNodeInGroup("zone_manager") is Main { EnableFullGamePhotoWorldRouting: true } main
            && SessionIdentity is { } session
            && main.TryGetStagedArrivalSaveTransform(session, out var stagedArrivalTransform))
            playerTransform = stagedArrivalTransform;
        return new SaveGameV3(
            SaveGameV3.CurrentSchemaVersion, _content.CampaignFingerprint,
            runtime.EventSequence, runtime, _clock.CaptureSnapshot(),
            _rngStreams.CaptureSnapshot(), _scheduler.CaptureSnapshot(),
            _capabilities.CaptureAll(), new WorldLocationId(CurrentZoneId),
            new SpawnPointId(CurrentSpawnPointId), playerTransform,
            player.CaptureSettings(), _playTimeSeconds)
        {
            ForestPassageObservation = CaptureForestPassageObservation()
        };
    }

    public bool IsSlotAvailable(string slot) => StoreHasSlot(SessionSaveStore, slot);

    // Main-menu Continue always describes the player's game, including after
    // returning from a debug visit. Pause/F9 use the current session's store.
    public bool IsPlayerSlotAvailable(string slot) => StoreHasSlot(_saveStore, slot);

    /// <summary>Old campaign slots remain in their original directory and are
    /// explicitly disclosed by the main menu when a PhotoWorlds campaign runs.</summary>
    public bool HasIncompatiblePhotoWorldSaves => _incompatiblePhotoWorldSaveStore is not null
        && (StoreHasSlot(_incompatiblePhotoWorldSaveStore, "quick")
            || StoreHasSlot(_incompatiblePhotoWorldSaveStore, CheckpointSlot));

    public bool IsPhotoWorldsCampaign => _content.HasPhotoWorlds;

    public bool CanPreparePhotoWorldCaption(string photoId) =>
        _kernel is not null && _content.HasPhotoWorlds
        && PhotoWorldState.CanPrepareCaption(_kernel.SelectState(), photoId);

    private static bool StoreHasSlot(AtomicSaveGameStore? store, string slot) =>
        store is not null && (File.Exists(store.SlotPath(slot)) || File.Exists(store.BackupPath(slot)));

    private SaveGameV3 PreparePhotoWorldSave(SaveGameV3 save)
    {
        if (!_content.HasPhotoWorlds) return save;
        var preparedState = PhotoWorldState.PrepareSnapshotForLoad(
            save.Runtime.State, _content.CampaignId, _content.CampaignExactVersion);
        preparedState = PrepareCompatiblePhotoBookCatalog(preparedState);
        preparedState = PrepareTamaraFenceQuestForLoad(preparedState);
        return save with { Runtime = save.Runtime with { State = preparedState } };
    }

    /// <summary>
    /// SAVE-003 Continue contract: a slot is loadable when the atomic store
    /// holds a primary or backup payload for it. The load itself re-verifies
    /// the campaign fingerprint and fails safely (state untouched) when the
    /// payload is invalid, so callers can gate a Continue action on this
    /// query without a second save-format owner.
    /// </summary>
    public bool HasLoadableSlot(string slot) => IsSlotAvailable(slot);

    public Task<(string Slot, string Description)?> FindContinueAsync() => FindContinueAsync(_saveStore);

    internal Task<(string Slot, string Description)?> FindSessionContinueAsync() => FindContinueAsync(SessionSaveStore);

    private async Task<(string Slot, string Description)?> FindContinueAsync(AtomicSaveGameStore? store)
    {
        if (store is null) return null;
        (string Slot, string Description)? newest = null;
        var latestTime = DateTime.MinValue;
        foreach (var slot in new[] { "quick", CheckpointSlot })
        {
            try
            {
                var loaded = await store.LoadAsync(slot, _content.CampaignFingerprint,
                    prepareForLoad: PreparePhotoWorldSave);
                var path = loaded.RecoveredFromBackup ? store.BackupPath(slot) : store.SlotPath(slot);
                var time = File.GetLastWriteTimeUtc(path);
                if (time < latestTime) continue;
                latestTime = time;
                var place = ContinuePlace(loaded.Save);
                var recovery = loaded.RecoveredFromBackup ? " · резервная копия" : "";
                newest = (slot, $"{place} · {time.ToLocalTime():dd.MM HH:mm}{recovery}");
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // The store validates both primary and backup; an incompatible
                // or damaged slot stays untouched and is not offered to Continue.
            }
        }
        return newest;
    }

    private string ContinuePlace(SaveGameV3 save)
    {
        // A photo visit preserves the village location for return. Its
        // saved campaign scene identifies where Continue actually resumes.
        if (_content.HasPhotoWorlds && save.Runtime.State.TryGetProperty("activeScene", out var scene)
            && scene.ValueKind == JsonValueKind.String)
        {
            var title = scene.GetString() switch
            {
                "urman.fullgame:scene/pw-prologue" => "urman.fullgame:text/pw-scene-prologue-title",
                "urman.fullgame:scene/pw-niva-arrival" => "urman.fullgame:text/pw-scene-niva-arrival-title",
                "urman.fullgame:scene/pw-forest" => "urman.fullgame:text/pw-scene-forest-title",
                "urman.fullgame:scene/pw-river" => "urman.fullgame:text/pw-scene-river-title",
                "urman.fullgame:scene/pw-house" => "urman.fullgame:text/pw-scene-house-title",
                "urman.fullgame:scene/pw-common" => "urman.fullgame:text/pw-scene-common-title",
                "urman.fullgame:scene/pw-cellar" => "urman.fullgame:text/pw-scene-cellar-title",
                _ => null
            };
            if (title is not null) return _content.ResolveText(title);
        }

        return save.CurrentZone.Value switch
        {
            "village_day" => "Деревня",
            "house_old_pc" => "Дом", "fap_clinic" => "ФАП",
            "zirat_road" => "Дорога к зирату", "kara_urman_night" => "Кромка леса", _ => "Кара-Урман"
        };
    }

    /// <summary>
    /// SAVE-003 New Game contract: begin a fresh narrative session without
    /// deleting any existing slot (Continue must keep working) and without
    /// wiping the player's live user settings. The runtime kernel,
    /// capabilities, logical clock, RNG streams and scheduler are rebuilt
    /// exactly as at first boot, the campaign entrypoint is re-applied, and
    /// the player is placed at the canonical arrival spawn.
    /// </summary>
    public Task<bool> StartNewGameAsync() => StartSessionAsync(debugSession: false);

    public Task<bool> StartDebugSessionAsync() => StartSessionAsync(debugSession: true);

    private async Task<bool> StartSessionAsync(bool debugSession)
    {
        var player = FindPlayer();
        if (_loadingSlot || _loadPreparing || _photoVisitCanceling || _prologueArrivalLoading || _content is null || player is null)
        {
            GD.PushWarning("New game is unavailable before the runtime and player are ready.");
            return false;
        }

        await CancelPhotoVisitTransitionAsync();
        CancelQueuedForcedCheckpoint();
        if (NeedsPhysicalRecovery) return await StartRecoverySessionAsync(debugSession, player);
        _loadPreparing = true;
        _loadingTimeSampleUsec = Time.GetTicksUsec();
        player.SetSessionTransition(true);
        PlayTimeBoundary?.Invoke("load-start");
        // The first image of the journey belongs to the bus. The album comes later.
        var loadingScreen = LoadingScreenUi.Show(this, string.Empty, showPhotos: false);
        var sessionStarted = false;
        try
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            sessionStarted = await CreateFreshSessionAsync(debugSession, player);
            if (sessionStarted) CompleteInitialMenuWorld();
            return sessionStarted;
        }
        catch (Exception error)
        {
            NeedsPhysicalRecovery = true;
            GD.PushError($"New game physical preparation failed: {error.Message}");
            return false;
        }
        finally
        {
            loadingScreen.Hide();
            SampleLoadingTime();
            _loadPreparing = false;
            player.SetSessionTransition(NeedsPhysicalRecovery || InitialMenuAwaitingWorld);
            PlayTimeBoundary?.Invoke(sessionStarted ? "load-restored" : "load-failed");
            if (NeedsPhysicalRecovery) ShowPhysicalRecoveryMenu();
        }
    }

    private async Task<bool> CreateFreshSessionAsync(bool debugSession, FirstPersonController player)
    {
        ResetAudioCuePresentation();
        var preservedSettings = player.CaptureSettings();
        IsDebugSession = debugSession;
        CreateNewSession();
        CurrentZoneId = "village_day";
        CurrentSpawnPointId = "arrival";
        if (!await InitializeEntrypointAsync())
            throw new InvalidDataException("The new session entrypoint was rejected.");

        var physicalWorldReady = false;
        if (GetTree().GetFirstNodeInGroup("zone_manager") is Main main)
        {
            var session = _kernel!;
            var sceneId = ActiveSceneId ?? string.Empty;
            if (!await main.PreloadPhotoSceneAsync(sceneId) || !ReferenceEquals(session, _kernel))
                throw new InvalidDataException("The new game's photo scene resource could not be prepared.");
            if (Main.IsPhotoWorldScene(sceneId))
            {
                if (!(await ProjectReservedPhotoWorldAsync(main, session, sceneId)).Ready)
                    throw new InvalidDataException("The new game's photo scene or supported player pose could not be prepared.");
                physicalWorldReady = true;
            }
            else if (!debugSession && InitialMenuAwaitingWorld && !_content.HasPhotoWorlds
                && CurrentZoneId == "village_day" && CurrentSpawnPointId == "arrival"
                && WinterStreetCache.Enabled)
            {
                if (!await main.EnterWinterStreetAsync(this, player))
                {
                    // Imported GLBs can embed PortableCompressedTexture2D. Godot
                    // normally discards their bytes when uploading to Metal.
                    // Retain them only for this build so the sector can be saved.
                    var keep = PortableCompressedTexture2D.IsKeepingAllCompressedBuffers();
                    PortableCompressedTexture2D.SetKeepAllCompressedBuffers(true);
                    try
                    {
                        main.SwitchZone(CurrentZoneId, CurrentSpawnPointId);
                        await ProjectPhysicalWorldAsync();
                        if (main.ConnectedWorld is { IsBuilt: true } world)
                            WinterStreetCache.Write(world);
                    }
                    finally
                    {
                        PortableCompressedTexture2D.SetKeepAllCompressedBuffers(keep);
                    }
                    physicalWorldReady = true;
                }
            }
            else main.SwitchZone(CurrentZoneId, CurrentSpawnPointId);
        }

        if (!physicalWorldReady) await ProjectPhysicalWorldAsync();
        player.ApplySettings(preservedSettings);
        QueueRuntimeStateChanged();
        GD.Print(debugSession
            ? "SaveGameV3 debug session started; saves use debug-savegames."
            : "SaveGameV3 new game session started; existing slots untouched.");
        return true;
    }

    public async void QuickLoad()
    {
        _ = await LoadSlotAsync("quick");
    }

    public Task<bool> LoadSlotAsync(string slot) => LoadFromStoreAsync(slot, SessionSaveStore, IsDebugSession);

    public Task<bool> LoadPlayerSlotAsync(string slot) => LoadFromStoreAsync(slot, _saveStore, debugSession: false);

    private async Task<bool> LoadFromStoreAsync(string slot, AtomicSaveGameStore? store, bool debugSession)
    {
        if (FindPlayer()?.InIntro == true) return false;
        if (_loadingSlot || _loadPreparing || _photoVisitCanceling || _prologueArrivalLoading || store is null || FindPlayer() is not { } player)
        {
            GD.PushWarning("Quick load is unavailable before the runtime and player are ready.");
            return false;
        }

        await CancelPhotoVisitTransitionAsync();
        var sessionBeforeLoad = _kernel;
        var startedWithoutPhysicalWorld = InitialMenuAwaitingWorld;
        var forestObservationBeforeLoad = CaptureForestPassageObservation();
        var loadSucceeded = false;
        var recoveredFromBackup = false;
        var resumeWaterReturn = false;
        SaveGameV3? previousSave = _physicalRecoverySave;
        SaveGameV3? restoredSave = null;
        var previousDebugSession = IsDebugSession;
        var projectionApplied = false;
        var rolledBack = false;
        // Reserve the load while live owners finish their normal commits. Input,
        // save and new-game are blocked without opening dispatch during projection.
        CancelQueuedForcedCheckpoint();
        _loadPreparing = true;
        player.SetSessionTransition(true);
        _loadingTimeSampleUsec = Time.GetTicksUsec();
        PlayTimeBoundary?.Invoke("load-start");
        CancelRinatPresentation();
        // A load is a presentation boundary even while the atomic store is
        // reading. Do not let a pre-load world one-shot leak into the result.
        UiFoley.StopWorld(GetTree());
        var audio = GetTree().GetFirstNodeInGroup("audio_cue_ui") as AudioCueUi;
        var wasPaused = audio?.IsPaused ?? false;
        audio?.SetPaused(true);
        var loadingScreen = LoadingScreenUi.Show(this, "Загрузка сохранения", "Возвращаемся в Кара-Урман");
        try
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            // Preflight each primary/backup candidate before the store accepts
            // it. A migration remains in memory until an ordinary save writes it.
            var result = await store.LoadAsync(slot, _content.CampaignFingerprint,
                prepareForLoad: PreparePhotoWorldSave);
            recoveredFromBackup = result.RecoveredFromBackup;
            var saveToRestore = result.Save;
            // Preserve the live physical owners through the same snapshot used
            // by SaveSlotAsync. This rollback is in memory and never writes a slot.
            if (!NeedsPhysicalRecovery && !startedWithoutPhysicalWorld)
            {
                if (GetTree().GetFirstNodeInGroup("vehicle_fleet") is VehicleFleet fleet
                    && !await fleet.FlushForSaveAsync())
                    throw new InvalidOperationException("The current vehicle state could not be captured before loading.");
                if (GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld world
                    && !await world.FlushFacilitiesForSaveAsync())
                    throw new InvalidOperationException("The current facility state could not be captured before loading.");
                if (AlsuStreetWalkPresentation.SessionOwner(GetTree()) is { } companion
                    && !await companion.FlushForSaveAsync())
                    throw new InvalidOperationException("Alsu's current physical position could not be captured before loading.");
            }
            if (!ReferenceEquals(sessionBeforeLoad, _kernel))
                throw new InvalidOperationException("The runtime session changed while reading the save.");
            if (!startedWithoutPhysicalWorld)
                previousSave ??= CaptureSessionSave(player) with { ForestPassageObservation = forestObservationBeforeLoad };
            _loadingSlot = true;
            _loadPreparing = false;
            projectionApplied = true;
            await RestoreLoadedWorldAsync(saveToRestore, debugSession, player, loadingScreen.ShowVillageStage);
            NeedsPhysicalRecovery = false;
            // The selected world now has its real supported pose. Transfer the
            // reservation to the existing visit-recovery owner, which can write
            // its normal checkpoint; bootstrap completion still waits below.
            if (startedWithoutPhysicalWorld) InitialMenuAwaitingWorld = false;
            // Settling a returning ticket archives it. Retain the visual beat
            // only for this load, and only publish it after successful placement.
            resumeWaterReturn = ActivePhotoVisit() is { } pending
                && pending.GetProperty("status").GetString() == "returning"
                && IsFirstCompletedWaterVisit(pending, _kernel!);
            await SettleLoadedPhotoVisitAsync(saveRecoveredCheckpoint: true, loadingScreen);
            restoredSave = saveToRestore;
            _physicalRecoverySave = null;
            // Current profile settings remain authoritative across story loads.
            CompleteInitialMenuWorld();
            loadSucceeded = true;
        }
        catch (Exception exception)
        {
            // A slot that was never written is an ordinary answer (nothing to
            // continue); an existing but unreadable slot is a real fault.
            if (StoreHasSlot(store, slot)) GD.PushError($"SaveGameV3 load failed: {exception.Message}");
            else GD.PushWarning($"SaveGameV3 load skipped: slot '{slot}' does not exist ({exception.Message})");
            if (projectionApplied && startedWithoutPhysicalWorld)
            {
                // There was no live game behind this title menu to roll back.
                // Keep the rejected slot untouched and offer the normal retry
                // or recovery New Game without inventing a placeholder save.
                NeedsPhysicalRecovery = true;
                _physicalRecoverySave = null;
            }
            else if (projectionApplied && previousSave is not null)
            {
                try
                {
                    // Begin the old projection in this continuation, before
                    // physics can advance at a rejected saved vehicle position.
                    await RestoreLoadedWorldAsync(previousSave, previousDebugSession, player);
                    NeedsPhysicalRecovery = false;
                    await SettleLoadedPhotoVisitAsync(saveRecoveredCheckpoint: false, loadingScreen);
                    restoredSave = previousSave;
                    _physicalRecoverySave = null;
                    rolledBack = true;
                    GD.Print("SaveGameV3 rejected the loaded placement; the previous session was restored.");
                }
                catch (Exception rollbackException)
                {
                    NeedsPhysicalRecovery = true;
                    _physicalRecoverySave = previousSave;
                    GD.PushError($"SaveGameV3 could not restore the previous physical placement: {rollbackException.Message}");
                }
            }
        }
        finally
        {
            // A short async load may begin and end between two process frames.
            // Subtract that measured interval from the next accrual as well.
            SampleLoadingTime();
            _loadingSlot = false;
            _loadPreparing = false;
            if (startedWithoutPhysicalWorld && !loadSucceeded) InitialMenuAwaitingWorld = true;
            if (restoredSave is not null)
                RestoreForestPassageObservation(restoredSave.ForestPassageObservation, player, restoredSave.PlayerTransform);
            else if (!projectionApplied && ReferenceEquals(sessionBeforeLoad, _kernel))
                RestoreForestPassageObservation(forestObservationBeforeLoad, player);
            // Pending photo visits may still recover their recorded exterior
            // origin. Keep that physical handoff covered until it is settled.
            loadingScreen.Hide();
            player.SetSessionTransition(NeedsPhysicalRecovery || InitialMenuAwaitingWorld);
            QueueRuntimeStateChanged();
            PlayTimeBoundary?.Invoke(loadSucceeded ? "load-restored" : "load-failed");
            if (audio is not null && IsInstanceValid(audio)) audio.SetPaused(wasPaused || NeedsPhysicalRecovery);
            if (NeedsPhysicalRecovery) ShowPhysicalRecoveryMenu();
            if (loadSucceeded)
            {
                if (resumeWaterReturn && SessionIdentity is { } loaded) player.QueueWaterPrintReturn(loaded);
                ReplayIncompleteFinale();
            }
            else if (!NeedsPhysicalRecovery && (rolledBack || ReferenceEquals(sessionBeforeLoad, _kernel))
                && ActiveSceneId == "urman.chapter1:scene/forest" && !HasActiveMainMenu()
                && IsInteractionAvailable("urman.chapter1:interaction/forest-rinat-intervention"))
            {
                // A failed read kept the original world, but deliberately
                // cancelled its pending presentation. Reconstruct only cues
                // from that reachable scene, never its state-changing effects.
                ResetAudioCuePresentation();
                if (audio is not null && IsInstanceValid(audio)) audio.SetPaused(wasPaused);
                ReplayIncompleteFinale();
            }
        }
        if (loadSucceeded) GD.Print(recoveredFromBackup
            ? "SaveGameV3 restored from the last working backup."
            : "SaveGameV3 restored.");
        return loadSucceeded;
    }

    private async Task RestoreLoadedWorldAsync(SaveGameV3 save, bool debugSession, FirstPersonController player,
        Action<Act1ConnectedWorld.VillageStage>? reportStage = null)
    {
        // Resolve the candidate resource before replacing the current session
        // or testing a loaded pose. The existing projection/load guards remain.
        if (GetTree().GetFirstNodeInGroup("zone_manager") is Main resourceOwner
            && !await resourceOwner.PreloadPhotoSceneAsync(save.Runtime.State.GetProperty("activeScene").GetString()!))
            throw new InvalidDataException("The saved photo scene resource could not be prepared.");
        if (Act1ConnectedWorld.NeedsLegacyBabaiHouseWorld(save)
            && GetTree().GetFirstNodeInGroup("zone_manager") is Main legacyHouseOwner
            && legacyHouseOwner.PrepareLegacyBabaiSaveWorld() is { } legacyHouseWorld)
            save = legacyHouseWorld.AdaptLegacyBabaiHouseSave(save);
        ResetAudioCuePresentation();
        RestoreSession(save);
        IsDebugSession = debugSession;
        if (_content.HasPhotoWorlds)
        {
            // A player may already have left through the book before either optional inspection.
            await ReconcileRestoredQuestAsync("urman.fullgame:quest/pw-w03", "house_camera_position_seen");
            await ReconcileRestoredQuestAsync("urman.fullgame:quest/pw-w05", "cellar_response_seen");
            if (TamaraFenceSnapshotNow() is { Crashed: true, Delivered: 6 })
                await ReconcileRestoredQuestAsync(TamaraQuestId);
        }

        async Task ReconcileRestoredQuestAsync(string questId, string? factId = null)
        {
            var state = save.Runtime.State;
            if (factId is not null && (!state.GetProperty("quests").TryGetProperty(questId, out var quest)
                || quest.GetProperty("status").GetString() != QuestStatuses.Active
                || !PhotoWorldState.EvaluateCondition(JsonSerializer.SerializeToElement(new
                    { op = "photoworlds.fact.observed", factId }), state))) return;
            // SessionIdentity stays hidden by the load reservation.
            var restoredSession = _kernel!;
            await _questCoordinator.ReconcileAsync(restoredSession,
                prefix => $"{prefix}:{Interlocked.Increment(ref _interactionSequence):D8}", questId);
            if (!ReferenceEquals(restoredSession, _kernel))
                throw new InvalidDataException($"The runtime session changed while restoring {questId}.");
        }
        var projectedPhoto = false;
        var placedAtNivaArrival = false;
        if (GetTree().GetFirstNodeInGroup("zone_manager") is Main main)
        {
            var sceneId = ActiveSceneId ?? string.Empty;
            if (Main.IsPhotoWorldScene(sceneId))
            {
                player.ApplyPortableTransform(save.PlayerTransform);
                if (!(await ProjectReservedPhotoWorldAsync(main, _kernel!, sceneId, preserveLoadedTransform: true)).Ready)
                    throw new InvalidDataException("The loaded photo scene or supported player pose could not be prepared.");
                projectedPhoto = true;
            }
            else
            {
                var session = _kernel;
                var arrival = _content.HasPhotoWorlds && main.EnableFullGamePhotoWorldRouting && sceneId == Main.NivaArrivalSceneId;
                if (!await main.PrepareConnectedWorldAsync(arrival ? "village_day" : save.CurrentZone.Value,
                        () => _loadingSlot && ReferenceEquals(session, _kernel), reportStage))
                    throw new InvalidDataException("Could not prepare the saved village for the current session.");
                if (arrival)
                {
                    // The cabin is presentation-only. Its one standing exit is
                    // the village arrival, including for old saves with W01 feet.
                    if (!main.MountLoadedNivaArrival() || CurrentZoneId != "village_day" || CurrentSpawnPointId != "arrival")
                        throw new InvalidDataException("The loaded Niva arrival could not be placed at the village stop.");
                    placedAtNivaArrival = true;
                }
                else main.SwitchZone(save.CurrentZone.Value, save.SpawnPoint.Value);
            }
        }
        if (!projectedPhoto)
        {
            if (!placedAtNivaArrival) player.ApplyPortableTransform(save.PlayerTransform);
            if (!placedAtNivaArrival && save.CurrentZone.Value == "village_day"
                && GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld { Market: { } market })
            {
                var session = _kernel;
                await market.PrepareSavedShelvesAsync(player.GlobalPosition,
                    () => _loadingSlot && ReferenceEquals(session, _kernel));
            }
            await ProjectPhysicalWorldAsync();
            if (!placedAtNivaArrival && save.CurrentZone.Value == "village_day"
                && GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld village
                && village.TryResolveLegacyCanteenPose(player, out var canteenPose))
            {
                player.ApplyPortableTransform(canteenPose);
                await ProjectPhysicalWorldAsync();
                if (GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: not null, HasValidHeldPose: false })
                    throw new InvalidDataException("The loaded held item is blocked inside the relocated canteen.");
                GD.Print($"act1-loaded-canteen-migration: from={save.PlayerTransform.Position} to={canteenPose.Position}");
            }
        }
        if (!player.VehicleControlled && !player.CanCrouchAt(player.GlobalPosition)
            && GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld restoredWorld
            && restoredWorld.TryResolveLegacyMosqueCarpetFeet(player, out var carpetFeet))
        {
            var original = player.CapturePortableTransform();
            player.ApplyPortableTransform(new PlayerTransform(new(carpetFeet.X, carpetFeet.Y, carpetFeet.Z), original.RotationDegrees));
            // Reproject the same saved owners, including an actually held item,
            // at the corrected feet. No slot or narrative state is rewritten.
            await ProjectPhysicalWorldAsync();
            if (GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: not null, HasValidHeldPose: false })
                throw new InvalidDataException("The loaded held item is blocked above the restored mosque carpet.");
            GD.Print($"act1-loaded-floor-migration: mosque-timber-to-carpet from={original.Position} to={carpetFeet}");
        }
        if (!player.VehicleControlled
            && GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld compactHouseWorld
            && compactHouseWorld.TryResolveCompactBabaiHouseFeet(player, out var houseFeet))
        {
            var original = player.CapturePortableTransform();
            player.ApplyPortableTransform(new PlayerTransform(new(houseFeet.X, houseFeet.Y, houseFeet.Z), original.RotationDegrees));
            await ProjectPhysicalWorldAsync();
            if (GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: not null, HasValidHeldPose: false })
                throw new InvalidDataException("The loaded held item is blocked in the compacted house.");
            GD.Print($"act1-loaded-house-migration: compact-footprint from={original.Position} to={houseFeet}");
        }
        // A valid small-space save may require crouching. Reject the placement
        // only when even that real capsule cannot fit after the world is restored.
        if (!player.VehicleControlled && !player.FitsRestoredPose())
            throw new InvalidDataException("The loaded player's physical position is blocked.");
    }

    internal async Task ProjectPhysicalWorldAsync()
    {
        if (GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld world)
            world.ProjectLoadedPhysicalState();
        // Stage every saved body before querying their contacts. The fleet's
        // existing physics barrier publishes its scene transforms; a companion
        // query before that barrier could collide with a previous chassis pose.
        var companion = AlsuStreetWalkPresentation.SessionOwner(GetTree());
        companion?.ProjectLoadedPhysicalState(deferValidation: true);
        if (GetTree().GetFirstNodeInGroup("vehicle_fleet") is VehicleFleet fleet
            && !await fleet.CompleteLoadedProjectionAsync())
            throw new InvalidDataException(fleet.ProjectionFailure ?? "The loaded vehicle placement could not be verified.");
        if (companion is not null) await companion.CompleteLoadedPhysicalProjectionAsync();
    }

    public const string CheckpointSlot = "checkpoint";

    /// <summary>
    /// SAVE-004 writes one rolling checkpoint at stable investigation beats.
    /// Committed world consequences and excerpts selected in an existing
    /// source also save immediately, including while its reader remains open.
    /// PhotoWorld scene actions and dialogue choices with committed effects also
    /// save without waiting for a scene transition. Opening a reader or choosing
    /// a line without effects does not force a save.
    /// </summary>
    private static readonly string[] CheckpointScenes =
    [
        "urman.chapter1:scene/evidence-official-death",
        "urman.chapter1:scene/evidence-internal-register",
        "urman.chapter1:scene/evidence-tatarwiki-reread",
        "urman.chapter1:scene/zirat-road"
    ];

    private string? _lastCheckpointScene;
    private bool _checkpointBusy;
    private TaskCompletionSource<bool>? _queuedForcedCheckpoint;
    private RuntimeKernel? _queuedForcedCheckpointSession;
    private bool _loadingSlot;
    private bool _loadPreparing;
    private CancellationTokenSource? _photoVisitCancellation;
    private TaskCompletionSource<bool>? _photoVisitCompletion;
    private bool _photoVisitCanceling;
    internal bool PhotoVisitPreparationCancelled { get; private set; }

    private JsonElement? ActivePhotoVisit() => _content is { HasPhotoWorlds: true } && _kernel?.SelectState().GetProperty("photoworlds")
        .GetProperty("visits").GetProperty("active") is { ValueKind: JsonValueKind.Object } visit ? visit.Clone() : null;

    private async Task CancelPhotoVisitTransitionAsync()
    {
        if (_photoVisitCompletion is not { } completion) return;
        _photoVisitCanceling = true;
        try
        {
            _photoVisitCancellation?.Cancel();
            await completion.Task;
        }
        finally { _photoVisitCanceling = false; }
    }

    private async Task<bool> DispatchPhotoVisitCommandAsync(RuntimeKernel session, string type, string visitId, object? data = null)
    {
        if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
        var payload = data is null ? new JsonObject() : JsonSerializer.SerializeToNode(data)!.AsObject();
        payload["namespaceId"] = PhotoWorldState.NamespaceId;
        payload["campaignId"] = _content.CampaignId;
        payload["campaignExactVersion"] = _content.CampaignExactVersion;
        payload["visitId"] = visitId;
        var result = await session.DispatchAsync(new GameCommand(
            $"{type}:{visitId}:{Interlocked.Increment(ref _interactionSequence):D8}", type, JsonSerializer.SerializeToElement(payload)));
        if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
        if (result.Status != CommandStatus.Committed)
        {
            GD.PushWarning($"PhotoWorld visit rejected: {result.Error?.Code} {result.Error?.Message}");
            return false;
        }
        QueueRuntimeStateChanged();
        return true;
    }

    private JsonElement CapturePhotoReturnTicket(RuntimeKernel session, FirstPersonController player, string worldId, Main main)
    {
        if (!TryGetPhotoVisitEntryOrigin(worldId,
                out var originZone, out var originAnchor, out var fixedSafeNode)
            || CurrentZoneId != originZone)
            throw new InvalidOperationException("The photo visit's authored physical origin is not active.");
        var pose = player.CapturePortableTransform();
        if (originAnchor == "PW_HOME_TABLE")
        {
            if (!main.TryGetPhotoVisitOriginAnchor(originZone, originAnchor, out var table)
                || !Main.TryGetPhotoReturnStance(player, originAnchor, table, out var feet))
                throw new InvalidOperationException("The family table has no supported return stance.");
            pose = pose with { Position = new(feet.X, feet.Y, feet.Z) };
        }
        var audio = GetTree().GetFirstNodeInGroup("ambient_audio") as AmbientAudioDirector
            ?? throw new InvalidOperationException("The origin audio owner is not ready.");
        if (string.IsNullOrWhiteSpace(AtmosphereProfiles.AppliedProfileId) || string.IsNullOrWhiteSpace(audio.CurrentStemId))
            throw new InvalidOperationException("The origin atmosphere and ambience must be applied before preparing a visit.");
        if (main.ConnectedWorld is not { } world
            || !world.TryCaptureHouseholdAudioSchedule(out var householdSchedule))
            throw new InvalidOperationException("The origin household audio schedule is not ready.");
        var carry = GetTree().GetFirstNodeInGroup("carry_coordinator") as CarryCoordinator;
        return JsonSerializer.SerializeToElement(new
        {
            ticketId = Guid.NewGuid().ToString("N"), campaignId = _content.CampaignId, contentVersion = _content.CampaignExactVersion,
            originWorldId = originZone, originAnchorId = originAnchor, originSafeNode = fixedSafeNode ?? CurrentSpawnPointId,
            position = new { x = pose.Position.X, y = pose.Position.Y, z = pose.Position.Z },
            rotationY = pose.RotationDegrees.Y, pitch = pose.RotationDegrees.X, movementMode = "pedestrian",
            worldClock = new { tick = _clock.Tick },
            activeQuestContext = new { activeSceneId = ActiveSceneId, objectives = ActiveObjectives() },
            placedCarryableIds = carry?.Items.Where(item => item.State is CarryableProp.CarryState.Placed or CarryableProp.CarryState.Combined)
                .Select(item => item.ItemId).OrderBy(id => id, StringComparer.Ordinal).ToArray() ?? [],
            originProfileId = AtmosphereProfiles.AppliedProfileId,
            originAudioSnapshot = new { zoneId = audio.CurrentZoneId, stemId = audio.CurrentStemId,
                spawnPointId = audio.CurrentSubKey, physicalSheltered = audio.HasMeta("physicalSheltered") && audio.GetMeta("physicalSheltered").AsBool(),
                householdSchedule },
            entryPlayTimeSeconds = _playTimeSeconds,
            preparedAtRevision = session.CaptureSnapshot().EventSequence
        });
    }

    private async Task<bool> RestorePhotoHouseholdScheduleAsync(
        RuntimeKernel session, Main main, JsonElement ticket, CancellationToken cancellationToken = default)
    {
        if (!ticket.GetProperty("originAudioSnapshot").TryGetProperty("householdSchedule", out var schedule))
            return true; // Historical tickets predate this presentation snapshot.
        var world = main.ConnectedWorld;
        var deadline = Time.GetTicksMsec() + 5000;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
                || !ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing
                || !GodotObject.IsInstanceValid(main) || !main.IsInsideTree() || main.IsQueuedForDeletion()
                || world is null || !GodotObject.IsInstanceValid(world) || !world.IsInsideTree()
                || world.IsQueuedForDeletion() || !ReferenceEquals(world, main.ConnectedWorld)) return false;
            if (world.TryRestoreHouseholdAudioSchedule(session, ticket.GetProperty("ticketId").GetString()!, schedule))
                return true;
            if (Time.GetTicksMsec() >= deadline) return false;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task<bool> RecoverPhotoVisitAsync(RuntimeKernel session, bool abortActive = false,
        bool saveRecoveredCheckpoint = true, Action<Act1ConnectedWorld.VillageStage>? reportStage = null)
    {
        if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
        if (ActivePhotoVisit() is not { } visit) return true;
        if (GetTree().GetFirstNodeInGroup("zone_manager") is not Main main) return false;
        var id = visit.GetProperty("visitId").GetString()!;
        var status = visit.GetProperty("status").GetString();
        var worldId = visit.GetProperty("worldId").GetString()!;
        var ticket = visit.GetProperty("returnTicket").Clone();
        if (status == "active" && !abortActive)
            return await main.CompletePhotoVisitProjectionAsync(session, worldId, allowCrouchedPhotoPose: true);
        if (status is not ("prepared" or "active" or "returning")) return false;
        // Both commands switch the logical scene to home. Reserve the route
        // before dispatch, or its notification can synchronously mount the
        // entire village during Continue, before the loading UI can repaint.
        bool Current() => ReferenceEquals(session, _kernel) && !_loadingSlot && !_loadPreparing;
        Task<bool> RecoverOrigin() => status == "returning"
            ? DispatchPhotoVisitCommandAsync(session, PhotoWorldCommandHandler.VisitReturn, id, new { recoverOrigin = true })
            : DispatchPhotoVisitCommandAsync(session, PhotoWorldCommandHandler.VisitAbort, id,
                new { returnPlayTimeSeconds = _playTimeSeconds });
        if (!await main.PreparePhotoReturnAsync(RecoverOrigin, Current, reportStage) || !Current()) return false;
        if (!await main.CompletePhotoVisitProjectionAsync(session, worldId, ticket)
            || !ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
        if (!await RestorePhotoHouseholdScheduleAsync(session, main, ticket)
            || !ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
        _clock = LogicalClock.Restore(new(ticket.GetProperty("worldClock").GetProperty("tick").GetInt64()));
        if (status == "returning"
            && !await DispatchPhotoVisitCommandAsync(session, PhotoWorldCommandHandler.VisitFinishReturn, id,
                new { returnPlayTimeSeconds = _playTimeSeconds })) return false;
        if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
        if (saveRecoveredCheckpoint) await SaveCheckpointAsync(force: true);
        return ReferenceEquals(session, _kernel) && !_loadingSlot && !_loadPreparing;
    }

    private static bool IsFirstCompletedWaterVisit(JsonElement visit, RuntimeKernel session) =>
        visit.GetProperty("worldId").GetString() == "W02"
        && visit.TryGetProperty("worldCompletedOnEntry", out var wasComplete)
        && wasComplete.ValueKind == JsonValueKind.False
        && PhotoWorldState.IsWorldCompleted(session.SelectState(), "W02");

    private async Task<bool> DispatchPhotoVisitInteractionAsync(CompiledInteractionContent interaction, Main main, RuntimeKernel session)
    {
        if (_photoVisitCompletion is not null || _photoVisitCanceling || FindPlayer() is not { } player) return false;
        var worldId = PhotoVisitWorldForInteraction(interaction.Id);
        if (worldId is null || !PhotoWorldState.TryGetVisitRoute(worldId, out var sourceScene, out _)) return false;
        var entering = IsPhotoVisitEntry(interaction.Id);
        var completedBankReturn = interaction.Id == "urman.fullgame:interaction/pw-common-return";
        var bookReturn = interaction.Id == CurrentPhotoBookReturnInteractionId;
        var visitOnEntry = ActivePhotoVisit();
        var returnInteraction = interaction;
        if (bookReturn && ShouldUseCompletedW04BankReturn(visitOnEntry))
        {
            const string commonBankReturnId = "urman.fullgame:interaction/pw-common-return";
            if (!_content.TryGetInteraction(commonBankReturnId, out var bankReturn)
                || bankReturn.SourceSceneId != sourceScene
                || bankReturn.TargetSceneId != "urman.fullgame:scene/pw-bank-approach"
                || bankReturn.Effects.GetArrayLength() != 0)
                return false;

            // Keep bookReturn true for the album's post-transition save, while
            // using the same checked bank route as the first physical C08 exit.
            returnInteraction = bankReturn;
            completedBankReturn = true;
        }
        if (completedBankReturn && visitOnEntry is { } calmVisit
            && calmVisit.GetProperty("worldId").GetString() == "W04"
            && calmVisit.TryGetProperty("worldCompletedOnEntry", out var completedOnEntry)
            && completedOnEntry.ValueKind == JsonValueKind.True)
        {
            // A calm revisit uses the existing home route instead of replaying
            // the first completion's authored meeting at the bank.
            if (!_content.TryGetInteraction(PhotoBookCommonReturnInteractionId, out var homeReturn)
                || homeReturn.SourceSceneId != sourceScene || homeReturn.TargetSceneId != "urman.fullgame:scene/pw-home"
                || homeReturn.Effects.GetArrayLength() != 0)
                return false;
            returnInteraction = homeReturn;
            completedBankReturn = false;
        }
        bool ReturnAvailable() => IsInteractionAvailable(interaction.Id)
            && (returnInteraction.Id == interaction.Id || IsInteractionAvailable(returnInteraction.Id));
        // A saved `returning` visit will recover to its origin on Continue.
        // Check the authored exit before starting that durable transition.
        if (!entering && !ReturnAvailable()) return false;

        // Legacy checkpoints have no invented ticket. Retain their authored
        // exit, but verify and save the actual destination after projection.
        if (!entering && ActivePhotoVisit() is null)
        {
            if (!await DispatchCompiledInteractionAsync(interaction) || !ReferenceEquals(session, _kernel)
                || _loadingSlot || _loadPreparing) return false;
            if (completedBankReturn)
            {
                if (!await main.CompletePhotoVisitProjectionAsync(session, worldId, completedBankReturn: true)) return false;
                var saved = await SaveCheckpointAsync(force: true);
                if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing) return false;
                if (!saved) player.NotifyTraversal("Вы вернулись, но автосохранение не удалось. Сохранитесь через меню.");
                return true;
            }
            if (bookReturn) return true;
            // The early book caller saves after the same supported home check.
            var outcome = await CompletePhotoBookHomeReturnAsync(session);
            if (outcome == PhotoBookReturnOutcome.ReturnedSaveFailed)
                FindPlayer()?.NotifyTraversal("Вы вышли из снимка, но автосохранение не удалось. Сохранитесь через меню.");
            return outcome != PhotoBookReturnOutcome.Failed;
        }
        if (!entering && ActivePhotoVisit() is { } activeVisit
            && activeVisit.GetProperty("worldId").GetString() != worldId) return false;
        if (entering && (!IsInteractionAvailable(interaction.Id) || PhotoBookForestPhysicalBlockReason(requirePhysicalWorld: true, interaction.Id) is not null
            || !main.CanPreparePhotoVisit(player, worldId, CurrentZoneId, CurrentSpawnPointId))) return false;
        var completion = new TaskCompletionSource<bool>();
        using var cancellation = new CancellationTokenSource();
        _photoVisitCancellation = cancellation;
        PhotoVisitPreparationCancelled = false;
        _photoVisitCompletion = completion;
        _loadingTimeSampleUsec = Time.GetTicksUsec();
        bool Current() => ReferenceEquals(session, _kernel) && !_loadingSlot && !_loadPreparing
            && !cancellation.IsCancellationRequested && !NeedsPhysicalRecovery;
        var succeeded = false;
        var returnCheckpointSaved = false;
        var firstRiverReturn = false;
        var throughWindow = false;
        string? ownedVisitId = null;
        LoadingScreenUi? resourceLoading = null;
        player.SetSessionTransition(true);
        try
        {
            if (entering)
            {
                var ticket = CapturePhotoReturnTicket(session, player, worldId, main);
                var id = Guid.NewGuid().ToString("N");
                ownedVisitId = id;
                if (!await DispatchPhotoVisitCommandAsync(session, PhotoWorldCommandHandler.VisitPrepare, id,
                        new { worldId, returnTicket = ticket }) || !Current()) return false;
                if (!await SaveCheckpointAsync(force: true, cancellationToken: cancellation.Token) || !Current()) return false;
                var print = PhotoBookPhotos().FirstOrDefault(photo => photo.Mounted
                    && PhotoBookEntryInteractionForPhoto(photo.PhotoId) == interaction.Id);
                resourceLoading = LoadingScreenUi.Show(this, print?.Title ?? "Открываем снимок",
                    cancel: cancellation.Cancel, showPhotos: false,
                    entryPhoto: print is null ? null : JournalUi.PhotoBookFrontTexture(print.PhotoId));
                if (!await main.PreloadPhotoSceneAsync(sourceScene, cancellation.Token,
                        resourceLoading.SetResourceProgress) || !Current()) return false;
                // Cancellation owns only this preparation. Once narrative entry
                // begins, finish the normal projection/recovery transaction.
                resourceLoading.FinishPhotoPreload();
                if (!await DispatchCompiledInteractionAsync(interaction) || !Current()) return false;
                var projection = await ProjectReservedPhotoWorldAsync(main, session, sourceScene, prepareVisitStart: true);
                if (!projection.Ready || projection.VisitStartNode is not { } actualStartNode || !Current()) return false;
                var seedBytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                    $"{_content.CampaignId}:{_content.CampaignExactVersion}:{worldId}"));
                var seed = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(seedBytes);
                if (!await DispatchPhotoVisitCommandAsync(session, PhotoWorldCommandHandler.VisitCommit, id,
                        new { safeNodeId = actualStartNode, seed }) || !Current()) return false;
                if (!await SaveCheckpointAsync(force: true, cancellationToken: cancellation.Token) || !Current()) return false;
            }
            else
            {
                if (DisplayServer.GetName() != "headless")
                {
                    var destination = completedBankReturn ? "к Алсу на берег" : PhotoBookReturnDestination();
                    var print = CurrentPhotoBookVisitPhotoId is { } photoId ? JournalUi.PhotoBookFrontTexture(photoId) : null;
                    resourceLoading = LoadingScreenUi.Show(this, $"Возвращение {destination ?? "в деревню"}",
                        showPhotos: false, entryPhoto: print);
                    if (completedBankReturn && print is not null && DevelopCommonHillPrint() is { } ownPhoto)
                        resourceLoading.ShowReturnSpread(ownPhoto);
                    else if (print is not null && visitOnEntry is { } origin && IsFirstCompletedWaterVisit(origin, session)
                        && PhotoBookPhotos().Any(p => p.PhotoId == "P-FOREST" && p.Mounted))
                        resourceLoading.ShowReturnSpread(DevelopForestFieldPrint() ?? JournalUi.PhotoBookFrontTexture("P-FOREST"));
                    else if (print is not null && !bookReturn && worldId == "W03" && visitOnEntry is { } house
                        && house.GetProperty("returnTicket").GetProperty("originAnchorId").GetString() == "PW_HOME_PHOTO_ENTRY")
                    {
                        throughWindow = true;
                        resourceLoading.ShowHouseWindow(house.GetProperty("returnTicket").GetProperty("originAudioSnapshot"));
                    }
                    // Present the transition before committing the return.
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
                if (!IsInsideTree() || IsQueuedForDeletion() || !Current() || !ReturnAvailable()) return false;
                var visit = ActivePhotoVisit()!.Value;
                var id = visit.GetProperty("visitId").GetString()!;
                ownedVisitId = id;
                var ticket = visit.GetProperty("returnTicket").Clone();
                if (!await DispatchPhotoVisitCommandAsync(session, PhotoWorldCommandHandler.VisitReturn, id) || !Current()) return false;
                returnCheckpointSaved = await SaveCheckpointAsync(force: true, cancellationToken: cancellation.Token);
                if (!returnCheckpointSaved || !Current()) return false;
                if (!ReturnAvailable() || !await main.PreparePhotoReturnAsync(
                        () => DispatchCompiledInteractionAsync(returnInteraction), Current,
                        resourceLoading is null ? null : resourceLoading.ShowVillageStage) || !Current()) return false;
                if (!await main.CompletePhotoVisitProjectionAsync(session, worldId,
                    completedBankReturn ? null : ticket, completedBankReturn) || !Current()) return false;
                if (!await RestorePhotoHouseholdScheduleAsync(session, main, ticket, cancellation.Token) || !Current()) return false;
                if (!completedBankReturn)
                    _clock = LogicalClock.Restore(new(ticket.GetProperty("worldClock").GetProperty("tick").GetInt64()));
                if (!await DispatchPhotoVisitCommandAsync(session, PhotoWorldCommandHandler.VisitFinishReturn, id,
                    new { completedRoute = completedBankReturn, returnPlayTimeSeconds = _playTimeSeconds }) || !Current()) return false;
                // The visit remembers completion at entry. Neither leaving
                // early nor reopening the print can repeat this first return.
                firstRiverReturn = IsFirstCompletedWaterVisit(visit, session);
                // The book caller already writes its post-projection checkpoint.
                if (!bookReturn)
                {
                    var saved = await SaveCheckpointAsync(force: true, cancellationToken: cancellation.Token);
                    if (!Current()) return false;
                    if (!saved) player.NotifyTraversal("Вы вернулись, но автосохранение не удалось. Сохранитесь через меню.");
                }
            }
            succeeded = true;
            return true;
        }
        catch (Exception error)
        {
            GD.PushWarning($"PhotoWorld visit transition failed: {error.GetType().Name}: {error.Message}");
            return false;
        }
        finally
        {
            try
            {
                if (!succeeded && ReferenceEquals(session, _kernel) && !_loadingSlot && !_loadPreparing)
                {
                    var visit = ActivePhotoVisit();
                    if (visit is { } existing && existing.GetProperty("visitId").GetString() != ownedVisitId)
                        visit = null;
                    var returning = visit?.GetProperty("status").GetString() == "returning";
                    var cancelledAtSource = returning && !cancellation.IsCancellationRequested
                        && ActiveSceneId == sourceScene;
                    var recovered = visit is null;
                    if (cancelledAtSource)
                    {
                        recovered = await DispatchPhotoVisitCommandAsync(session, PhotoWorldCommandHandler.VisitCancelReturn,
                            visit!.Value.GetProperty("visitId").GetString()!);
                        // A confirmed returning snapshot must not survive the
                        // cancelled return. Do not retry an already failed disk.
                        if (recovered && returnCheckpointSaved)
                            recovered = await SaveCheckpointAsync(force: true)
                                && ReferenceEquals(session, _kernel) && !_loadingSlot && !_loadPreparing;
                    }
                    else if (visit is not null && (!returning || cancellation.IsCancellationRequested))
                        recovered = await RecoverPhotoVisitAsync(session, abortActive: entering,
                            reportStage: resourceLoading is null ? null : resourceLoading.ShowVillageStage);
                    if (!recovered && ReferenceEquals(session, _kernel) && !_loadingSlot && !_loadPreparing)
                        NeedsPhysicalRecovery = true;
                }
            }
            catch (Exception error)
            {
                if (ReferenceEquals(session, _kernel)) NeedsPhysicalRecovery = true;
                GD.PushError($"PhotoWorld visit recovery failed: {error.Message}");
            }
            finally
            {
                if (resourceLoading is not null && GodotObject.IsInstanceValid(resourceLoading))
                {
                    // The journal still has to save the restored pose and close its page.
                    if (throughWindow && succeeded && Current() && IsInsideTree())
                    {
                        player.MatchPrintLens(49f);
                        resourceLoading.RevealWorld(true);
                    }
                    else if (!succeeded || !Current() || !IsInsideTree()
                        || GetTree().GetFirstNodeInGroup("journal_ui") is not JournalUi journal
                        || !journal.HoldPhotoUntilClosed(this, session, resourceLoading))
                        resourceLoading.Hide();
                }
                if (ReferenceEquals(_photoVisitCompletion, completion))
                {
                    SampleLoadingTime();
                    _photoVisitCancellation = null;
                    _photoVisitCompletion = null;
                    if (ReferenceEquals(session, _kernel) && !_loadingSlot && !_loadPreparing
                        && GodotObject.IsInstanceValid(player))
                    {
                        PhotoVisitPreparationCancelled = entering && cancellation.IsCancellationRequested && !NeedsPhysicalRecovery;
                        player.SetSessionTransition(NeedsPhysicalRecovery);
                        if (succeeded && firstRiverReturn && !NeedsPhysicalRecovery)
                            player.QueueWaterPrintReturn(session);
                        if (PhotoVisitPreparationCancelled) player.NotifyTraversal("Переход отменён. Вы остались у точки входа.");
                        Input.MouseMode = player.ModalOpen || NeedsPhysicalRecovery || HasActiveMainMenu()
                            ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
                    }
                }
                completion.TrySetResult(true);
                if (ReferenceEquals(session, _kernel) && NeedsPhysicalRecovery) ShowPhysicalRecoveryMenu();
            }
        }
    }

    // Pose is checked at the instant of the attempt, not cached with narrative
    // state. Technical runtimes without a connected world retain their contract.
    internal bool CanPhysicallyUseInteraction(string interactionId)
    {
        if (_loadingSlot || _loadPreparing || InitialMenuAwaitingWorld || NeedsPhysicalRecovery) return false;
        if (!HasRequiredWorldState(interactionId)) return false;
        if (PhotoVisitWorldForInteraction(interactionId) is not null)
        {
            if (IsPhotoVisitEntry(interactionId))
            {
                if (PhotoBookForestPhysicalBlockReason(requirePhysicalWorld: false, interactionId) is not null) return false;
            }
            else if (PhotoBookReturnPhysicalBlockReason(requirePhysicalWorld: false) is not null) return false;
        }
        if ((interactionId is "urman.chapter1:interaction/talk-alsu"
                or "urman.fullgame:interaction/pw-alsu-before-w04-talk"
                or "urman.fullgame:interaction/pw-alsu-leaf-talk")
            && AlsuStreetWalkPresentation.SessionOwner(GetTree()) is { PhysicalAccessReady: false }) return false;
        if (IsSourceExcerptAction(interactionId)) return IsSourceExcerptAuthorized(interactionId);
        if (interactionId == RinatPresencePresentation.ObservationId)
            return RinatPresencePresentation.Current(GetTree())?.CanObserveRoadside() == true;
        if (interactionId == "urman.chapter1:interaction/forest-rinat-intervention")
            return SessionIdentity is { } session && ReferenceEquals(session, _rinatInterventionAuthorizedSession);
        if (interactionId == "urman.chapter1:interaction/mark-underdeck-quiet")
        {
            if (CurrentZoneId is not ("village_day" or "zirat_road" or "kara_urman_night")) return false;
        }
        var world = GetTree().GetFirstNodeInGroup("act1_connected_world") as Act1ConnectedWorld;
        return world is null || (world.CanUseSmallSpaceInteraction(interactionId)
            && world.CanUseObservationInteraction(interactionId)
            && world.CanUseFacilityInteraction(interactionId)
            && world.CanUseShopSupplyInteraction(interactionId));
    }

    public async Task<bool> DispatchInteractionAsync(string interactionId)
    {
        var session = SessionIdentity;
        if (session is null || !CanPhysicallyUseInteraction(interactionId))
        {
            return false;
        }

        if (_content.TryGetInteraction(interactionId, out var interaction))
        {
            if (_content.HasPhotoWorlds && PhotoVisitWorldForInteraction(interactionId) is not null
                && GetTree().GetFirstNodeInGroup("zone_manager") is Main { EnableFullGamePhotoWorldRouting: true } main)
                return await DispatchPhotoVisitInteractionAsync(interaction, main, session);
            if (ShouldShowPrologueArrivalLoading(interaction))
                return await DispatchPrologueArrivalAsync(interaction, session);
            return await DispatchInteractionWithCheckpointAsync(interaction, session);
        }

        GD.PushWarning($"Ignoring interaction that is not present in the compiled campaign: {interactionId}");
        return false;
    }

    private async Task<bool> DispatchInteractionWithCheckpointAsync(CompiledInteractionContent interaction, RuntimeKernel session)
    {
        var sceneBeforeDispatch = ActiveSceneId;
        var dispatched = await DispatchCompiledInteractionAsync(interaction);
        if (dispatched && ReferenceEquals(session, SessionIdentity) && !_loadingSlot && !_loadPreparing)
        {
            var hasEffects = interaction.Effects.GetArrayLength() > 0;
            var committedPhotoWorldSceneTransition = _content.HasPhotoWorlds
                && interaction.SourceSceneId.StartsWith("urman.fullgame:scene/pw-", StringComparison.Ordinal)
                && interaction.TargetSceneId is { } targetSceneId
                && targetSceneId.StartsWith("urman.fullgame:scene/pw-", StringComparison.Ordinal)
                && sceneBeforeDispatch is not null
                && ActiveSceneId == targetSceneId
                && ActiveSceneId != sceneBeforeDispatch;
            var committedPhotoWorldAction = _content.HasPhotoWorlds
                && interaction.WorldLocations is null
                && interaction.TargetSceneId is null
                && sceneBeforeDispatch is not null
                && ActiveSceneId == sceneBeforeDispatch
                && hasEffects;
            var forceCheckpoint = committedPhotoWorldSceneTransition
                || (hasEffects
                    && ((interaction.WorldLocations is not null || IsSourceExcerptAction(interaction.Id))
                        || committedPhotoWorldAction));
            var saved = await SaveCheckpointAsync(force: forceCheckpoint);
            if (forceCheckpoint && !saved && ReferenceEquals(session, SessionIdentity) && !_loadPreparing)
                GD.PushWarning($"Checkpoint after {interaction.Id} was not saved.");
        }

        return dispatched;
    }

    internal async Task<bool> SaveCheckpointAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        if (_loadingSlot || _loadPreparing || InitialMenuAwaitingWorld || _content is null || ActiveSceneId is not { } scene
            || _kernel is not { } session)
        {
            return false;
        }

        if (!force && (!CheckpointScenes.Contains(scene) || _lastCheckpointScene == scene))
        {
            return false;
        }

        if (FindPlayer()?.IsClimbingLadder == true)
        {
            _checkpointAfterLadder = true;
            return false;
        }

        if (_checkpointBusy)
        {
            if (!force || !ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing)
                return false;

            if (_queuedForcedCheckpoint is null
                || !ReferenceEquals(_queuedForcedCheckpointSession, session))
            {
                _queuedForcedCheckpoint?.TrySetResult(false);
                _queuedForcedCheckpointSession = session;
                _queuedForcedCheckpoint = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            return await _queuedForcedCheckpoint.Task;
        }

        _checkpointBusy = true;
        TaskCompletionSource<bool>? queuedOnEntry = null;
        if (_queuedForcedCheckpoint is { } queued)
        {
            if (ReferenceEquals(_queuedForcedCheckpointSession, session)) queuedOnEntry = queued;
            else queued.TrySetResult(false);
            _queuedForcedCheckpoint = null;
            _queuedForcedCheckpointSession = null;
        }

        try
        {
            var saved = await WriteCheckpointForSessionAsync(session, scene, cancellationToken);
            queuedOnEntry?.TrySetResult(saved);

            while (_queuedForcedCheckpoint is { } pending)
            {
                var pendingSession = _queuedForcedCheckpointSession;
                if (pendingSession is null || !ReferenceEquals(pendingSession, _kernel)
                    || _loadingSlot || _loadPreparing)
                {
                    _queuedForcedCheckpoint = null;
                    _queuedForcedCheckpointSession = null;
                    pending.TrySetResult(false);
                    continue;
                }

                if (FindPlayer()?.IsClimbingLadder == true)
                {
                    _checkpointAfterLadder = true;
                    break;
                }

                var pendingScene = ActiveSceneId;
                _queuedForcedCheckpoint = null;
                _queuedForcedCheckpointSession = null;
                var pendingSaved = false;
                try
                {
                    if (pendingScene is not null)
                        pendingSaved = await WriteCheckpointForSessionAsync(pendingSession, pendingScene);
                }
                catch
                {
                    pending.TrySetResult(false);
                    throw;
                }
                pending.TrySetResult(pendingSaved);
            }

            return saved;
        }
        catch
        {
            queuedOnEntry?.TrySetResult(false);
            _queuedForcedCheckpoint?.TrySetResult(false);
            _queuedForcedCheckpoint = null;
            _queuedForcedCheckpointSession = null;
            throw;
        }
        finally
        {
            _checkpointBusy = false;
        }
    }

    private async Task<bool> WriteCheckpointForSessionAsync(RuntimeKernel session, string scene, CancellationToken cancellationToken = default)
    {
        if (!ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing || _content is null)
            return false;
        if (FindPlayer()?.IsClimbingLadder == true)
        {
            _checkpointAfterLadder = true;
            return false;
        }

        var saved = await SaveSlotAsync(CheckpointSlot, cancellationToken);
        if (!saved || !ReferenceEquals(session, _kernel) || _loadingSlot || _loadPreparing)
            return false;

        _lastCheckpointScene = scene;
        GD.Print($"checkpoint: auto-saved at {scene}");
        return true;
    }

    private void CancelQueuedForcedCheckpoint()
    {
        _queuedForcedCheckpoint?.TrySetResult(false);
        _queuedForcedCheckpoint = null;
        _queuedForcedCheckpointSession = null;
    }

    public void SetWorldLocation(string zoneId, string spawnPointId)
    {
        _ = new WorldLocationId(zoneId);
        _ = new SpawnPointId(spawnPointId);
        CurrentZoneId = zoneId;
        CurrentSpawnPointId = spawnPointId;
        QueueRuntimeStateChanged();
    }

    public IReadOnlyList<OldPcDocumentContent> OldPcDocuments => _content.OldPcDocuments
        .Select(document => document with
        {
            Title = ResolveWorldText(document.Title),
            BodyMarkdown = ResolveWorldText(document.BodyMarkdown)
        }).ToArray();

    public IReadOnlyList<CompiledChatContent> OldPcChats => _content.Chats
        .Select(chat => chat with { Title = ResolveWorldText(chat.Title) }).ToArray();

    public IReadOnlyList<CompiledHintContent> OldPcHints => _content.Hints;

    /// <summary>
    /// Read-only projection of vocabulary already encountered in the shared
    /// narrative state. The UI can show the first Tatar layer without creating
    /// a second dictionary or changing runtime state.
    /// </summary>
    public IReadOnlyList<ResolvedVocabularyEntry> LearnedVocabulary()
    {
        if (_kernel is null)
        {
            return [];
        }

        var state = _kernel.SelectState();
        if (!state.TryGetProperty("vocabulary", out var vocabulary)
            || vocabulary.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        var firstSources = FirstVocabularySources(_kernel);
        var learned = new List<ResolvedVocabularyEntry>();
        foreach (var entry in _content.VocabularyEntries)
        {
            if (!vocabulary.TryGetProperty(entry.Id, out var value)
                || value.ValueKind != JsonValueKind.Object
                || !value.TryGetProperty("status", out var status)
                || status.GetString() is not ("guessed" or "confirmed"))
            {
                continue;
            }

            var sourceId = firstSources.TryGetValue(entry.Id, out var historicalSource)
                ? historicalSource
                : value.TryGetProperty("sourceId", out var currentSource)
                    ? currentSource.GetString() ?? string.Empty
                    : string.Empty;
            var sourceWasObserved = firstSources.ContainsKey(entry.Id)
                || WasVocabularyDocumentOpened(sourceId);
            var source = sourceWasObserved ? _content.ResolveVocabularySource(sourceId) : null;
            var sourceText = source is null ? string.Empty : ResolveWorldText(source.Text);
            learned.Add(new ResolvedVocabularyEntry(
                entry.Id,
                entry.Term,
                entry.Language,
                entry.Meaning,
                status.GetString()!)
            {
                SourceId = sourceId,
                SourceTitle = source is null
                    ? VocabularySourceTitle(sourceId)
                    : ResolveWorldText(source.Title),
                Examples = VocabularyExamples(sourceText, entry.Term)
            });
        }

        return learned;
    }

    private bool WasVocabularyDocumentOpened(string sourceId)
    {
        if (_kernel is null || string.IsNullOrEmpty(sourceId)) return false;
        var state = _kernel.SelectState();
        return state.TryGetProperty("presentation", out var presentation)
            && presentation.TryGetProperty("openedDocumentIds", out var opened)
            && opened.ValueKind == JsonValueKind.Array
            && opened.EnumerateArray().Any(item => item.GetString() == sourceId);
    }

    // A save can contain a status-only promotion that dropped the first
    // source. Read the ledger once per kernel, then maintain it on commit.
    private Dictionary<string, string>? _firstVocabularySources;

    private Dictionary<string, string> FirstVocabularySources(RuntimeKernel session)
    {
        if (_firstVocabularySources is not null) return _firstVocabularySources;
        var first = new Dictionary<string, string>(StringComparer.Ordinal);
        var earliest = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var occurrence in session.CaptureSnapshot().Occurrences)
        {
            if (!TryGetJsonProperty(occurrence.Result, "Events", out var resultEvents)
                || resultEvents.ValueKind != JsonValueKind.Array) continue;
            foreach (var gameEvent in resultEvents.EnumerateArray())
            {
                if (JsonString(gameEvent, "Type") != "vocabulary.learned"
                    || !TryGetJsonProperty(gameEvent, "Payload", out var payload)) continue;
                var wordId = JsonString(payload, "wordId");
                var sourceId = JsonString(payload, "sourceId");
                if (string.IsNullOrEmpty(wordId) || string.IsNullOrEmpty(sourceId)) continue;
                var sequence = TryGetJsonProperty(gameEvent, "Sequence", out var sequenceValue)
                    && sequenceValue.ValueKind == JsonValueKind.Number
                    && sequenceValue.TryGetInt64(out var parsedSequence)
                    ? parsedSequence
                    : long.MaxValue;
                if (earliest.TryGetValue(wordId, out var previous) && previous <= sequence) continue;
                earliest[wordId] = sequence;
                first[wordId] = sourceId;
            }
        }
        return _firstVocabularySources = first;
    }

    private static string VocabularySourceTitle(string sourceId) =>
        string.IsNullOrEmpty(sourceId)
            ? "Источник не записан"
            : sourceId.StartsWith("urman.starting-knowledge:", StringComparison.Ordinal)
                ? "Начальный уровень знания"
                : "Источник пока не разрешён";

    private static IReadOnlyList<string> VocabularyExamples(string text, string term)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(term)) return [];
        return text.Replace("\r\n", "\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0
                && !line.StartsWith("#", StringComparison.Ordinal))
            .Select(line => SourceExcerptSelection.FormatPlainSourceText(line).Trim().TrimStart('>', '-', ' '))
            .Where(line => VocabularyTerms.TryFind(line, term, out _, out _))
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .ToArray();
    }

    private static string JsonString(JsonElement element, string name) =>
        TryGetJsonProperty(element, name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static bool TryGetJsonProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value)) return true;
        if (name.Length == 0) return false;
        var camelName = char.ToLowerInvariant(name[0]) + name[1..];
        return element.TryGetProperty(camelName, out value);
    }

    public JsonElement SelectRuntimeState() => _kernel?.SelectState()
        ?? throw new InvalidOperationException("Runtime kernel is unavailable.");

    /// <summary>
    /// The placement deviations of the carryable props and the cleared snow
    /// volumes, keyed by prop id. A missing key means the prop still sits where
    /// the authored layout put it, so the authored transforms stay in
    /// Act1ConnectedWorld and are never duplicated into the save.
    /// </summary>
    public JsonElement SelectWorldProps()
    {
        var state = SelectRuntimeState();
        if (!state.TryGetProperty(WorldPropsStateKey, out var props))
            return JsonSerializer.SerializeToElement(new JsonObject());
        if (props.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("World prop state must be a JSON object.");
        // The kernel owns this immutable snapshot and refreshes it on commit.
        return props;
    }

    public string? ActiveSceneId => _kernel?.SelectState().TryGetProperty("activeScene", out var activeScene) == true
        ? activeScene.GetString()
        : null;

    public bool IsWorldInteraction(string interactionId) =>
        _content.TryGetInteraction(interactionId, out var interaction) && interaction.WorldLocations is not null;

    // A consequence recorded by the physical mechanism is a saved prerequisite,
    // not a camera condition. Availability and dispatch must use the same owner.
    private bool HasRequiredWorldState(string interactionId)
    {
        if (interactionId == "urman.chapter1:interaction/first-night-sleep") return !FirstNightPassed;
        const string boardPrefix = "urman.chapter1:interaction/tamara-fence-take-board-";
        if (interactionId.StartsWith(boardPrefix, StringComparison.Ordinal)
            && int.TryParse(interactionId.AsSpan(boardPrefix.Length), out var board) && board is >= 1 and <= 6)
            return !TamaraFenceBoardTaken(board);
        return interactionId != "urman.chapter1:interaction/mark-underdeck-quiet"
            || (_kernel is not null && YardMechanism.Flag(SelectWorldProps(), "yard/loose-footboard"));
    }

    public bool IsInteractionAvailable(string interactionId)
    {
        if (_kernel is null || !HasRequiredWorldState(interactionId)
            || !_content.TryGetInteraction(interactionId, out var interaction) || interaction.JournalAction is not null)
        {
            return false;
        }

        var state = _kernel.SelectState();
        if (!OwnsInteraction(interaction, state)
            || !ContentRuleEngine.EvaluateAll(interaction.Conditions, state))
        {
            return false;
        }

        return interaction.TargetSceneId is null
            || ContentRuleEngine.EvaluateAll(_content.RequireScene(interaction.TargetSceneId).EntryConditions, state);
    }

    public IReadOnlyList<CompiledInteractionContent> JournalActions(IReadOnlyCollection<string> sourceIds)
    {
        if (_kernel is null || sourceIds.Count != 2 || sourceIds.Distinct(StringComparer.Ordinal).Count() != 2)
            return [];
        var found = JournalEntries().Select(entry => entry.SourceId).ToHashSet(StringComparer.Ordinal);
        if (sourceIds.Any(id => !found.Contains(id))) return [];
        return _content.JournalActions.Where(action => action.JournalAction!.SourceIds.All(sourceIds.Contains)
            && EvaluateConditions(action.Conditions)).ToArray();
    }

    public async Task<bool> CompareJournalSourcesAsync(string actionId, IReadOnlyCollection<string> sourceIds)
    {
        var action = JournalActions(sourceIds).FirstOrDefault(action => action.Id == actionId);
        if (action is null) return false;
        var result = await DispatchContentApplyAsync(
            $"journal-compare:{action.Id}:{Interlocked.Increment(ref _interactionSequence):D8}",
            action.Conditions, action.Effects, activeSceneId: null, journalSources: action.JournalAction!.SourceIds);
        if (result.Status != CommandStatus.Committed) return false;
        if (action.Effects.GetArrayLength() > 0) await SaveCheckpointAsync(force: true);
        return true;
    }

    public CompiledDialogueContent RequireDialogue(string dialogueId) => _content.RequireDialogue(dialogueId);

    internal const string FamilyReturnDialogue = "urman.fullgame:dialogue/pw-first-world-home";

    internal bool ToldFamilyAboutForest => HasDialogueChoice(FamilyReturnDialogue, "record-forest-discovery")
        || HasDialogueChoice(FamilyReturnDialogue, "record-school-forest-discovery");
    internal bool MentionedRiverWoman => HasDialogueChoice(FamilyReturnDialogue, "describe-water-woman");
    internal bool ToldFamilyAboutWater => MentionedRiverWoman || HasDialogueChoice(FamilyReturnDialogue, "describe-water-descent");

    public string ResolveDialogueStartNodeId(CompiledDialogueContent dialogue)
    {
        var entry = dialogue.EntryRoutes.FirstOrDefault(route => EvaluateConditions(route.Conditions))?.NodeId
            ?? dialogue.StartNodeId;
        // Resume only the active report. The authored routes still decide
        // which account is pending and when a later visit supersedes it.
        if (dialogue.Id != FamilyReturnDialogue) return entry;
        return entry switch
        {
            "forest-return-resolved" or "forest-return-school-copy" when ToldFamilyAboutForest => "forest-return-caption",
            "water-return" when ToldFamilyAboutWater => "water-return-account",
            _ => entry
        };
    }

    public CompiledSceneContent RequireScene(string sceneId) => _content.RequireScene(sceneId);

    public CompiledDocumentContent RequireDocument(string documentId)
    {
        var document = _content.RequireDocument(documentId);
        return document with
        {
            Title = ResolveWorldText(document.Title),
            BodyMarkdown = ResolveWorldText(document.BodyMarkdown)
                + (documentId == "urman.chapter1:document/shop-account-book" ? "\n\n" + ShopLedgerText() : string.Empty)
        };
    }

    /// <summary>The player's chosen Tatar level ("none"/"some"/"fluent"), the same one text variants follow.</summary>
    public string TatarLanguageLevel => FindPlayer()?.TatarLanguageLevel ?? "none";

    public string ResolveText(string textId) =>
        ResolveWorldText(_content.ResolveText(textId, FindPlayer()?.TatarLanguageLevel ?? "none"));

    public IReadOnlyList<string> TextIdsWithPrefix(string prefix) => _content.TextIdsWithPrefix(prefix);

    // The world registry owns displayed addresses. Save and quest references
    // stay as authored IDs; readers resolve again after a street-name change.
    public string ResolveWorldText(string text) =>
        (GetTree().GetFirstNodeInGroup("act1_connected_world") as Act1ConnectedWorld)
            ?.AddressRegistry?.ResolveText(text) ?? AuthoredAddressText.Resolve(text);

    public IReadOnlyList<ResolvedJournalEntry> JournalEntries()
    {
        if (_kernel is null)
        {
            return [];
        }

        var state = _kernel.SelectState();
        var knowledge = state.GetProperty("knowledge");
        return state.GetProperty("journal").EnumerateArray()
            .Select(item =>
            {
                var entry = _content.ResolveJournalEntry(item.GetProperty("entryId").GetString()!,
                    item.GetProperty("sourceId").GetString()!);
                entry = entry with
                {
                    Title = ResolveWorldText(entry.Title),
                    Body = ResolveWorldText(entry.Body)
                        + (entry.EntryId == "urman.chapter1:document/shop-account-book" ? "\n\n" + ShopLedgerText() : string.Empty),
                    SourceTitle = ResolveWorldText(entry.SourceTitle)
                };
                // Preserve the authored source and history. Only knowledge cards
                // carry a live conclusion status; a document remains a source.
                return knowledge.TryGetProperty(entry.EntryId, out var fact)
                    && fact.TryGetProperty("status", out var status)
                    ? entry with { Status = status.GetString() } : entry;
            })
            .ToArray();
    }

    /// <summary>
    /// Returns the active objective titles already derived by the runtime
    /// quest state. This is a presentation projection for JournalUi; it does
    /// not dispatch commands, add journal entries or become a second state
    /// owner.
    /// </summary>
    public IReadOnlyList<ResolvedObjectiveEntry> ActiveObjectives()
    {
        if (_kernel is null)
        {
            return [];
        }

        var state = _kernel.SelectState();
        if (!state.TryGetProperty("quests", out var quests)
            || quests.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        var result = new List<ResolvedObjectiveEntry>();
        foreach (var quest in _content.RuntimeQuests)
        {
            if (!quests.TryGetProperty(quest.Id, out var instance)
                || instance.ValueKind != JsonValueKind.Object
                || !instance.TryGetProperty("status", out var questStatus)
                || questStatus.GetString() != QuestStatuses.Active
                || !instance.TryGetProperty("stageIndex", out var stageIndexValue)
                || !instance.TryGetProperty("objectives", out var objectiveStates))
            {
                continue;
            }

            var stageIndex = stageIndexValue.GetInt32();
            var stages = quest.Definition.GetProperty("stages");
            if (stageIndex < 0 || stageIndex >= stages.GetArrayLength())
            {
                continue;
            }

            var stage = stages[stageIndex];
            var stageId = stage.GetProperty("id").GetString()!;
            if (!objectiveStates.TryGetProperty(stageId, out var stageStates))
            {
                continue;
            }

            foreach (var objective in stage.GetProperty("objectives").EnumerateArray())
            {
                var objectiveId = objective.GetProperty("id").GetString()!;
                if (!stageStates.TryGetProperty(objectiveId, out var objectiveState)
                    || !objectiveState.TryGetProperty("status", out var status)
                    || status.GetString() != ObjectiveStatuses.Active)
                {
                    continue;
                }

                result.Add(new(
                    quest.Id,
                    objectiveId,
                    ResolveText(objective.GetProperty("titleTextId").GetString()!)));
            }
        }

        return result;
    }

    public bool EvaluateConditions(JsonElement conditions) =>
        _kernel is not null && ContentRuleEngine.EvaluateAll(conditions, _kernel.SelectState());

    public async Task<bool> EnterDialogueNodeAsync(string dialogueId, string nodeId)
    {
        var session = SessionIdentity;
        if (session is null) return false;
        var dialogue = _content.RequireDialogue(dialogueId);
        var node = dialogue.Nodes.TryGetValue(nodeId, out var found)
            ? found
            : throw new KeyNotFoundException($"Unknown dialogue node {dialogueId}/{nodeId}.");
        var result = await DispatchContentApplyAsync(
            $"dialogue-node:{dialogueId}:{nodeId}:{Interlocked.Increment(ref _interactionSequence):D8}",
            node.Conditions,
            node.Effects,
            activeSceneId: null,
            expectedSession: session);
        if (result.Status == CommandStatus.Committed && ReferenceEquals(session, SessionIdentity))
            await RememberDialogueSpeakerAsync(dialogueId, node);
        return result.Status == CommandStatus.Committed;
    }

    public async Task<bool> OpenDocumentAsync(string documentId)
    {
        if (_kernel is null)
        {
            return false;
        }

        var document = _content.RequireDocument(documentId);
        var conditions = JsonSerializer.SerializeToElement(document.AccessConditions);
        // Merely entering an evidence scene does not mean the source was read.
        // Both physical documents and the old-PC reader confirm their raw
        // evidence here, inside the same access-checked transaction as opening.
        var effects = document.KnowledgeRefs.Select(knowledgeId =>
            JsonSerializer.SerializeToElement(new { op = "knowledge.set-status", knowledgeId, status = "confirmed" }))
            .Concat(document.OpenEffects.Select(item => item.Clone())).ToList();
        effects.Add(JsonSerializer.SerializeToElement(new { op = "document.open", documentId }));
        var result = await DispatchContentApplyAsync(
            $"document-open:{documentId}:{Interlocked.Increment(ref _interactionSequence):D8}",
            conditions,
            JsonSerializer.SerializeToElement(effects),
            activeSceneId: null);
        return result.Status == CommandStatus.Committed;
    }

    public async Task<bool> RecordJournalEntryAsync(string entryId, string sourceId)
    {
        if (_kernel is not { } session)
        {
            return false;
        }

        var result = await session.DispatchAsync(new GameCommand(
            $"journal-record:{entryId}:{Interlocked.Increment(ref _interactionSequence):D8}",
            NarrativeCommandHandlers.JournalRecord,
            JsonSerializer.SerializeToElement(new { entryId, sourceId })));
        if (result.Status == CommandStatus.Committed)
        {
            PresentRuntimeEvents(result.Events, session);
            QueueRuntimeStateChanged();
        }

        return result.Status == CommandStatus.Committed;
    }

    public void OpenDocumentUi(string documentId)
    {
        if (GetTree().GetFirstNodeInGroup("document_ui") is DocumentUi documentUi)
        {
            documentUi.Open(this, RequireDocument(documentId));
        }
    }

    internal enum DialogueChoiceOutcome { Rejected, Committed, CheckpointFailed }

    public async Task<bool> ChooseDialogueAsync(string dialogueId, string nodeId, string choiceId) =>
        await ChooseDialogueWithCheckpointAsync(dialogueId, nodeId, choiceId) != DialogueChoiceOutcome.Rejected;

    internal async Task<DialogueChoiceOutcome> ChooseDialogueWithCheckpointAsync(string dialogueId, string nodeId, string choiceId)
    {
        var session = SessionIdentity;
        if (session is null) return DialogueChoiceOutcome.Rejected;
        var sceneBeforeDispatch = ActiveSceneId;
        var dialogue = _content.RequireDialogue(dialogueId);
        var node = dialogue.Nodes[nodeId];
        var choice = node.Choices.Single(item => item.Id == choiceId);
        var conditions = Elements(choice.Conditions).ToList();
        var effects = Elements(choice.Effects).ToList();
        if (choice.NextNodeId is not null)
        {
            var target = dialogue.Nodes[choice.NextNodeId];
            conditions.AddRange(Elements(target.Conditions));
            effects.AddRange(Elements(target.Effects));
        }

        // This recollection changes the conversation at home via dialogueChoices alone.
        var firstShuraleAnswer = IsFirstShuraleAnswer(dialogueId, choiceId);
        var result = await DispatchContentApplyAsync(
            $"dialogue-choice:{dialogueId}:{nodeId}:{choiceId}:{Interlocked.Increment(ref _interactionSequence):D8}",
            JsonSerializer.SerializeToElement(conditions),
            JsonSerializer.SerializeToElement(effects),
            activeSceneId: null,
            dialogueChoice: new JsonObject
            {
                ["dialogueId"] = dialogueId,
                ["nodeId"] = nodeId,
                ["choiceId"] = choiceId
            },
            expectedSession: session);
        if (result.Status != CommandStatus.Committed) return DialogueChoiceOutcome.Rejected;
        // The first answer is already in dialogueChoices. Only the next one
        // confirms the family's knowledge and records the notebook entry.
        var familyReport = dialogueId == FamilyReturnDialogue
            && choice.NextNodeId is "forest-return-caption" or "water-return-account";
        if ((effects.Count > 0 || familyReport || firstShuraleAnswer) && _content.HasPhotoWorlds
            && ReferenceEquals(session, SessionIdentity) && !_loadingSlot && !_loadPreparing
            && sceneBeforeDispatch is not null && ActiveSceneId == sceneBeforeDispatch)
        {
            try
            {
                if (!await SaveCheckpointAsync(force: true)) return DialogueChoiceOutcome.CheckpointFailed;
            }
            catch (Exception error)
            {
                GD.PushWarning($"Dialogue checkpoint failed after commit: {error.Message}");
                return DialogueChoiceOutcome.CheckpointFailed;
            }
        }
        return DialogueChoiceOutcome.Committed;
    }

    public async Task<CommandDispatchResult> DispatchQuestLifecycleAsync(
        string occurrenceId,
        string questId,
        string lifecycleType,
        string? objectiveId = null)
    {
        if (_kernel is null)
        {
            throw new InvalidOperationException("Runtime kernel is unavailable.");
        }

        var result = await _kernel.DispatchAsync(_questCoordinator.Command(
            occurrenceId,
            questId,
            lifecycleType,
            objectiveId));
        if (result.Status == CommandStatus.Committed)
        {
            ReconcileQuestCapabilitySessions();
            QueueRuntimeStateChanged();
        }

        return result;
    }

    public void OpenDialogueUi(string dialogueId)
    {
        if (GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi dialogueUi)
        {
            dialogueUi.Open(this, dialogueId);
        }
    }

    public bool IsOldPcDocumentAccessible(string documentId)
    {
        if (_kernel is null)
        {
            return false;
        }

        var state = _kernel.SelectState();
        return _content.RequireOldPcDocument(documentId).AccessConditions.All(condition => ContentRuleEngine.Evaluate(condition, state));
    }

    public JsonElement OldPcState() => _capabilities?.Capture(OldPcInstanceId).State
        ?? throw new InvalidOperationException("Old PC capability is unavailable.");

    public void OpenOldPcUi()
    {
        if (GetTree().GetFirstNodeInGroup("old_pc_ui") is OldPcUi oldPcUi)
        {
            oldPcUi.Open(this);
        }
    }

    public async Task<JsonElement> HandleOldPcInputAsync(JsonElement input)
    {
        if (_kernel is not { } session || _capabilities is null)
        {
            throw new InvalidOperationException("Old PC capability is unavailable.");
        }

        var inputType = input.GetProperty("type").GetString()
            ?? throw new ArgumentException("Old PC input type is missing.");
        if (inputType is "section" or "desktop")
        {
            return _capabilities.Handle(OldPcInstanceId, input);
        }

        OldPcDocumentContent? document = null;
        if (inputType is "open" or "save")
        {
            document = _content.RequireOldPcDocument(input.GetProperty("documentId").GetString()!);
            if (!IsOldPcDocumentAccessible(document.Id))
            {
                throw new InvalidOperationException("Этот документ пока недоступен: не хватает найденных связей или понятого слова.");
            }
            if (inputType == "save" && !WasDocumentOpened(_kernel.SelectState(), document.Id))
                throw new InvalidOperationException("Сначала откройте документ и прочитайте его.");
        }

        var capabilityState = OldPcState();
        var sequence = capabilityState.GetProperty("nextActionSequence").GetInt64();
        var commandType = inputType switch
        {
            "search" => "oldpc.search",
            "open" => "oldpc.document.open",
            "save" => "oldpc.document.save",
            _ => throw new ArgumentException($"Unknown old PC input {inputType}.")
        };
        var payload = inputType switch
        {
            "search" => JsonSerializer.SerializeToElement(new
            {
                capabilityInstanceId = OldPcInstanceId,
                query = input.GetProperty("query").GetString() ?? string.Empty
            }),
            "open" => JsonSerializer.SerializeToElement(new
            {
                capabilityInstanceId = OldPcInstanceId,
                documentId = document!.Id,
                knowledgeRefs = document.KnowledgeRefs,
                openEffects = _content.RequireDocument(document.Id).OpenEffects
            }),
            "save" => JsonSerializer.SerializeToElement(new
            {
                capabilityInstanceId = OldPcInstanceId,
                documentId = document!.Id,
                knowledgeRefs = document.KnowledgeRefs
            }),
            _ => throw new ArgumentException($"Unknown old PC input {inputType}.")
        };
        var command = new GameCommand($"{OldPcInstanceId}:oldpc.{inputType}:{sequence}", commandType, payload);
        var result = await session.DispatchAsync(command);
        if (result.Status != CommandStatus.Committed)
        {
            throw new InvalidOperationException(result.Error?.Message ?? "Old PC command was rejected.");
        }

        await ReconcileQuestsAsync();
        PresentRuntimeEvents(result.Events, session);
        QueueRuntimeStateChanged();

        return _capabilities.Handle(OldPcInstanceId, input);
    }

    private void CreateNewSession()
    {
        var kernel = new RuntimeKernel(SeedOpeningState(SeedStartingVocabulary(_content.CreateInitialNarrativeState())), CreateHandlers());
        var capabilities = CreateCapabilities();
        var questCapabilities = new QuestCapabilitySessionOrchestrator(capabilities);
        try
        {
            questCapabilities.Reconcile(kernel.SelectState(), kernel.CaptureSnapshot().Claims);
        }
        catch
        {
            capabilities.Dispose();
            kernel.Dispose();
            throw;
        }

        _questCapabilities = null;
        ReplaceKernel(kernel);
        ReplaceCapabilities(capabilities);
        _questCapabilities = questCapabilities;
        _clock = new LogicalClock();
        _rngStreams = new OwnerRngStreams(0x55524d41);
        _scheduler = new DeterministicScheduler();
        _playTimeSeconds = 0;
        _interactionSequence = 0;
    }

    /// <summary>
    /// ACT1-LANG.1/.5: a chosen starting Tatar level seeds hypotheses only —
    /// never confirmations — so every confirmation-gated quest, question and
    /// reread keeps its gameplay gate. "none" (the default) and debug
    /// sessions seed nothing and preserve the historical arrival state.
    /// </summary>
    private JsonElement SeedStartingVocabulary(JsonElement initialState)
    {
        var level = FindPlayer()?.TatarLanguageLevel ?? "none";
        if (IsDebugSession || level is not ("some" or "fluent"))
        {
            return initialState;
        }

        var allowed = level == "fluent"
            ? new[] { "family", "everyday", "literary" }
            : new[] { "family" };
        var node = System.Text.Json.Nodes.JsonNode.Parse(initialState.GetRawText())!.AsObject();
        var vocabulary = node["vocabulary"]!.AsObject();
        foreach (var entry in _content.VocabularyEntries)
        {
            if (!allowed.Contains(entry.StartingKnowledge)) continue;
            vocabulary[entry.Id] = new System.Text.Json.Nodes.JsonObject
            {
                ["status"] = "guessed",
                ["sourceId"] = $"urman.starting-knowledge:{level}"
            };
        }

        return JsonSerializer.SerializeToElement(node);
    }

    internal readonly record struct ReadingWord(string Printed, string Term, string Meaning, bool Confirmed, int Offset);

    // In-line help only needs this passage. No projection of other sources,
    // locked material, or the save history while a conversation is in progress.
    internal List<ReadingWord> ReadingVocabulary(string text)
    {
        var words = new List<ReadingWord>();
        if (SessionIdentity is not { } session || _loadPreparing
            || !session.SelectState().TryGetProperty("vocabulary", out var state)
            || state.ValueKind != JsonValueKind.Object) return words;
        foreach (var entry in _content.VocabularyEntries)
        {
            if (!VocabularyTerms.TryFind(text, entry.Term, out var offset, out var length)
                || !state.TryGetProperty(entry.Id, out var item) || item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("status", out var status)
                || status.GetString() is not ("confirmed" or "guessed")) continue;
            words.Add(new(text.Substring(offset, length), entry.Term, entry.Meaning,
                status.GetString() == "confirmed", offset));
        }
        words.Sort((left, right) => left.Offset.CompareTo(right.Offset));
        return words;
    }

    /// <summary>
    /// ACT1-LANG.2: presentation surfaces report every text the player
    /// actually reads; unknown Tatar terms in it become heard hypotheses with
    /// their source. The kernel ladder keeps words from downgrading, and no
    /// journal, quest or confirmed knowledge is written here.
    /// </summary>
    public async Task ObserveVocabularyTextAsync(string text, string sourceId)
    {
        var session = SessionIdentity;
        var content = _content;
        if (session is null || content is null || _loadPreparing || string.IsNullOrEmpty(text) || string.IsNullOrEmpty(sourceId))
        {
            return;
        }

        bool Current() => ReferenceEquals(session, SessionIdentity) && !_loadPreparing
            && ReferenceEquals(content, _content);
        var state = session.SelectState();
        if (!state.TryGetProperty("vocabulary", out var vocabulary)
            || vocabulary.ValueKind != JsonValueKind.Object) return;
        // Preserve the actual text variant as evidence, never a line from
        // another language level. Pre-resolved IDs and documents stay intact.
        if (sourceId.Contains(":text/", StringComparison.Ordinal))
        {
            var variant = content.TextIdForLevel(sourceId, TatarLanguageLevel);
            if (variant != sourceId && ResolveWorldText(content.ResolveText(variant)) == text)
                sourceId = variant;
        }
        foreach (var entry in content.VocabularyEntries)
        {
            if (!VocabularyTerms.TryFind(text, entry.Term, out _, out _)) continue;

            var status = "guessed";
            if (vocabulary.TryGetProperty(entry.Id, out var existing)
                && existing.ValueKind == JsonValueKind.Object)
            {
                var existingStatus = existing.TryGetProperty("status", out var statusValue)
                    ? statusValue.GetString()
                    : null;
                var hasSource = existing.TryGetProperty("sourceId", out var existingSource)
                    && existingSource.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(existingSource.GetString());
                // Keep a first source already recorded either in the state or
                // in the runtime event ledger. A status-only content effect is
                // the one safe backfill case: preserve its ladder position and
                // attach the actual text source through the same handler.
                if (hasSource || (existingStatus is "guessed" or "confirmed"
                    && FirstVocabularySources(session).ContainsKey(entry.Id))) continue;
                if (existingStatus is "guessed" or "confirmed") status = existingStatus;
                else if (existingStatus is not null && existingStatus != "unknown") continue;
            }

            if (!Current()) return;
            CommandDispatchResult result;
            try
            {
                result = await session.DispatchAsync(new GameCommand(
                    $"vocabulary-observe:{entry.Id}:{sourceId}:{Interlocked.Increment(ref _interactionSequence):D8}",
                    NarrativeCommandHandlers.VocabularyLearn,
                    JsonSerializer.SerializeToElement(new { wordId = entry.Id, sourceId, status })));
            }
            catch (ObjectDisposedException) when (!Current())
            {
                return;
            }
            if (!Current()) return;
            GD.Print($"vocabulary.observe: term={entry.Term} status={result.Status} error={result.Error?.Message}");
            if (result.Status == CommandStatus.Committed)
            {
                PresentRuntimeEvents(result.Events, session);
                if (!Current()) return;
                QueueRuntimeStateChanged();
            }
        }
    }

    private async Task<bool> InitializeEntrypointAsync()
    {
        if (_kernel is null)
        {
            return false;
        }

        var scene = _content.RequireScene(_content.Entrypoint);
        var result = await DispatchContentApplyAsync(
            $"campaign-entry:{scene.Id}",
            scene.EntryConditions,
            scene.OnEnter,
            scene.Id);
        if (result.Status != CommandStatus.Committed)
        {
            GD.PushError($"Campaign entrypoint rejected: {result.Error?.Message}");
            return false;
        }
        return true;
    }

    private bool OwnsInteraction(CompiledInteractionContent interaction, JsonElement state) =>
        IsSourceExcerptAction(interaction.Id)
            ? OwnsSourceExcerptInteraction(interaction.Id)
            : interaction.WorldLocations is { } locations
            ? locations.Contains(CurrentZoneId, StringComparer.Ordinal)
            : state.TryGetProperty("activeScene", out var scene) && scene.GetString() == interaction.SourceSceneId;

    private async Task<bool> DispatchCompiledInteractionAsync(
        CompiledInteractionContent interaction,
        string? actionOccurrenceId = null)
    {
        var session = SessionIdentity;
        if (session is null || interaction.JournalAction is not null)
        {
            return false;
        }

        var state = session.SelectState();
        if (!OwnsInteraction(interaction, state))
        {
            GD.Print($"interaction-rejected: {interaction.Id} is not owned by the active scene");
            return false;
        }

        var conditions = Elements(interaction.Conditions).ToList();
        if (interaction.WorldLocations is null && !IsSourceExcerptAction(interaction.Id))
        {
            conditions.Add(JsonSerializer.SerializeToElement(new
            {
                op = "location.is",
                locationId = interaction.SourceSceneId
            }));
        }

        var effects = new List<JsonElement>();
        if (interaction.WorldLocations is null && state.GetProperty("activeScene").GetString() == interaction.SourceSceneId)
            effects.AddRange(Elements(_content.RequireScene(interaction.SourceSceneId).OnExit));

        effects.AddRange(Elements(interaction.Effects));
        if (interaction.TargetSceneId is not null)
        {
            var target = _content.RequireScene(interaction.TargetSceneId);
            conditions.AddRange(Elements(target.EntryConditions));
            effects.AddRange(Elements(target.OnEnter));
        }

        var effectPayload = JsonSerializer.SerializeToElement(effects);
        var result = await DispatchContentApplyAsync(
            actionOccurrenceId ?? $"content-interaction:{interaction.Id}:{Interlocked.Increment(ref _interactionSequence):D8}",
            JsonSerializer.SerializeToElement(conditions),
            effectPayload,
            interaction.TargetSceneId,
            expectedSession: session);
        if (!ReferenceEquals(session, SessionIdentity))
        {
            return false;
        }
        if (result.Status != CommandStatus.Committed)
        {
            GD.PushWarning($"Interaction {interaction.Id} rejected: {result.Error?.Code} {result.Error?.Message}");
            return false;
        }

        foreach (var gameEvent in result.Events)
        {
            GD.Print($"[{gameEvent.Sequence}] {gameEvent.Type}: {interaction.Id}");
        }

        return true;
    }

    /// <summary>
    /// Semantic-only dispatch for the existing fullgame flow smoke. It runs the
    /// same authored ownership, condition, effect and scene reducer as gameplay,
    /// while deliberately making no claim about a physical anchor or range check.
    /// </summary>
    internal async Task<bool> DispatchSemanticInteractionForSmokeAsync(
        string interactionId,
        string? actionOccurrenceId = null)
    {
        if (!_content.HasPhotoWorlds || !_content.TryGetInteraction(interactionId, out var interaction)) return false;
        return await DispatchCompiledInteractionAsync(interaction, actionOccurrenceId);
    }

    /// <summary>Commits the actual player-entered caption through the existing
    /// narrative kernel; source authorship is resolved from the authored print.</summary>
    public async Task<bool> PreparePhotoWorldCaptionAsync(string photoId, string captionText)
    {
        var session = SessionIdentity;
        if (!_content.HasPhotoWorlds || session is null || _loadingSlot || _loadPreparing) return false;
        var sceneBeforeDispatch = ActiveSceneId;
        var preparedById = _content.PhotoWorldCatalog.GetProperty("playerId").GetString()
            ?? throw new InvalidDataException("PhotoWorlds catalog has no player character ID.");
        var command = new GameCommand(
            $"photoworlds-caption:{Interlocked.Increment(ref _interactionSequence):D8}",
            NarrativeCommandHandlers.PhotoWorldCaptionPrepare,
            JsonSerializer.SerializeToElement(new { photoId, captionText, preparedById }));
        var result = await session.DispatchAsync(command);
        if (!ReferenceEquals(session, SessionIdentity)) return false;
        if (result.Status != CommandStatus.Committed)
        {
            GD.PushWarning($"PhotoWorlds caption rejected: {result.Error?.Code} {result.Error?.Message}");
            return false;
        }
        await ReconcileQuestsAsync(session);
        if (!ReferenceEquals(session, SessionIdentity)) return false;
        QueueRuntimeStateChanged();
        if (!_loadingSlot && !_loadPreparing && sceneBeforeDispatch is not null
            && ActiveSceneId == sceneBeforeDispatch)
            await SaveCheckpointAsync(force: true);
        return ReferenceEquals(session, SessionIdentity);
    }

    private async Task<CommandDispatchResult> DispatchContentApplyAsync(
        string occurrenceId,
        JsonElement conditions,
        JsonElement effects,
        string? activeSceneId,
        JsonObject? dialogueChoice = null,
        IReadOnlyList<string>? journalSources = null,
        string? commandType = null,
        RuntimeKernel? expectedSession = null)
    {
        var session = expectedSession ?? SessionIdentity;
        if (session is null || !ReferenceEquals(session, SessionIdentity))
        {
            return SessionInvalidatedResult();
        }

        var payload = new JsonObject
        {
            ["conditions"] = JsonNode.Parse(conditions.GetRawText()),
            ["effects"] = JsonNode.Parse(effects.GetRawText())
        };
        if (activeSceneId is not null)
        {
            payload["activeSceneId"] = activeSceneId;
        }

        if (journalSources is not null)
        {
            payload["journalSources"] = JsonSerializer.SerializeToNode(journalSources);
        }

        if (dialogueChoice is not null)
        {
            payload["dialogueChoice"] = dialogueChoice.DeepClone();
        }

        var resolvedCommandType = commandType
            ?? PhotoWorldCommandHandler.CommandTypeFor(effects)
            ?? NarrativeCommandHandlers.ContentApply;
        if (PhotoWorldCommandHandler.IsCommandType(resolvedCommandType))
        {
            payload["namespaceId"] = PhotoWorldState.NamespaceId;
            payload["campaignId"] = _content.CampaignId;
            payload["campaignExactVersion"] = _content.CampaignExactVersion;
        }

        var result = await session.DispatchAsync(new GameCommand(
            occurrenceId,
            resolvedCommandType,
            JsonSerializer.SerializeToElement(payload)));
        if (!ReferenceEquals(session, SessionIdentity))
        {
            return SessionInvalidatedResult();
        }
        if (result.Status == CommandStatus.Committed)
        {
            await ReconcileQuestsAsync(session);
            if (!ReferenceEquals(session, SessionIdentity))
            {
                return SessionInvalidatedResult();
            }
            PresentRuntimeEvents(result.Events, session);
            QueueRuntimeStateChanged();
        }

        return result;
    }

    private static CommandDispatchResult SessionInvalidatedResult() => new(
        CommandStatus.Rejected,
        null,
        JsonSerializer.SerializeToElement<object?>(null),
        new("SessionChanged", "The runtime session changed before the command could be reconciled."),
        []);

    private static IEnumerable<JsonElement> Elements(JsonElement array) =>
        array.EnumerateArray().Select(item => item.Clone());

    private void RestoreSession(SaveGameV3 save)
    {
        var kernel = RuntimeKernel.Restore(save.Runtime, CreateHandlers());
        var capabilities = CreateCapabilities(save.Capabilities);
        var questCapabilities = new QuestCapabilitySessionOrchestrator(capabilities);
        try
        {
            questCapabilities.Reconcile(save.Runtime.State, save.Runtime.Claims, save.Capabilities);
        }
        catch
        {
            capabilities.Dispose();
            kernel.Dispose();
            throw;
        }

        _questCapabilities = null;
        ReplaceKernel(kernel);
        ReplaceCapabilities(capabilities);
        _questCapabilities = questCapabilities;
        _clock = LogicalClock.Restore(save.Clock);
        _rngStreams = OwnerRngStreams.Restore(save.RngStreams);
        _scheduler = DeterministicScheduler.Restore(save.Scheduler);
        CurrentZoneId = save.CurrentZone.Value;
        CurrentSpawnPointId = save.SpawnPoint.Value;
        _playTimeSeconds = save.PlayTimeSeconds;
        _interactionSequence = save.Runtime.Occurrences.Count;
        QueueRuntimeStateChanged();
    }

    private void QueueRuntimeStateChanged()
    {
        if (_runtimeStateNotificationQueued || !IsInsideTree())
        {
            return;
        }

        _runtimeStateNotificationQueued = true;
        CallDeferred(nameof(FlushRuntimeStateChanged));
    }

    private void FlushRuntimeStateChanged()
    {
        _runtimeStateNotificationQueued = false;
        if (IsInsideTree())
        {
            RuntimeStateChanged?.Invoke();
        }
    }

    private Dictionary<string, RuntimeCommandHandler> CreateHandlers()
    {
        var handlers = NarrativeCommandHandlers.Create();
        foreach (var (commandType, handler) in PhotoWorldCommandHandler.Create())
        {
            handlers.Add(commandType, handler);
        }
        RegisterCommonNoteHandler(handlers);
        handlers.Add("world.interact", HandleWorldInteraction);
        handlers.Add("world.custody", HandleWorldCustody);
        handlers.Add("world.props", HandleWorldPropsSet);
        handlers.Add("world.props.register", HandleWorldPropsRegister);
        handlers.Add("oldpc.search", HandleOldPcPassthrough);
        handlers.Add("oldpc.document.open", HandleOldPcOpen);
        handlers.Add("oldpc.document.save", HandleOldPcSave);
        handlers.Add("shop.purchase", HandleShopPurchase);
        handlers.Add("shop.checkout", HandleMilashCheckout);
        handlers.Add("shop.use", HandleShopUse);
        handlers.Add("bathhouse.ignite", HandleBathIgnition);
        handlers.Add("npc.alsu.walk-checkpoint", HandleAlsuWalkCheckpoint);
        handlers.Add("tamara-fence.crash", HandleTamaraFenceCrash);
        handlers.Add("tamara-fence.deliver", HandleTamaraFenceDeliver);
        handlers.Add("quest.lifecycle", _questCoordinator.Handle);
        return handlers;
    }

    /// <summary>
    /// EX00 follow-up wiring, at the point named in
    /// act1_ex00_state_contract_design_2026-09-15.md. Ownership goes through
    /// CustodyStore.PlanBatch, so an item can never be claimed twice and a
    /// rejected transition produces no partial effect. The placement
    /// deviation, when one is supplied, rides in the same plan: one atomic
    /// dispatch, one snapshot, no second save path.
    /// </summary>
    private static CommandPlan HandleWorldCustody(GameCommand command, RuntimeCommandContext context)
    {
        var payload = command.Payload;
        var operations = payload.GetProperty("operations");
        var claimOwnerId = payload.TryGetProperty("claimOwnerId", out var owner) && owner.ValueKind == JsonValueKind.String
            ? owner.GetString()!
            : command.ActionOccurrenceId;
        var plan = CustodyStore.PlanBatch(context.State, operations, claimOwnerId, WorldPropsClaimScope);
        if (plan.Rejection is not null)
        {
            return plan;
        }

        // The custody plan rejected the batch by planting a non-finite
        // increment; recognise it and leave the batch alone.
        if (plan.Effects is null || plan.Effects.Any(effect => effect.Operation == StateEffectOperation.Increment))
        {
            return plan;
        }

        var custody = plan.Effects.FirstOrDefault(effect => effect.Key == CustodyStore.DefaultStateKey)?.Value;
        if (custody is { ValueKind: JsonValueKind.Array } items
            && items.EnumerateArray().Count(item => item.GetProperty("custodyOwnerId").GetString() == "player") > 1)
            return new CommandPlan(Rejection: new("carry-hands-full", "Put down the carried object before taking another one."));

        if (!payload.TryGetProperty("placement", out var placement)) return plan;

        var effects = plan.Effects.ToList();
        effects.Add(new StateEffect(StateEffectOperation.Set, WorldPropsStateKey,
            WritePlacement(context.State, placement)));
        return plan with { Effects = effects };
    }

    /// <summary>
    /// A props write with no ownership change: tool results and cleared snow.
    /// Kept separate from the custody handler because CustodyStore requires at
    /// least one operation and a tool use moves nothing.
    /// </summary>
    private static CommandPlan HandleWorldPropsSet(GameCommand command, RuntimeCommandContext context)
    {
        var placement = command.Payload.GetProperty("placement");
        return new CommandPlan(
            Effects: [new StateEffect(StateEffectOperation.Set, WorldPropsStateKey,
                WritePlacement(context.State, placement))],
            Events: [new("world.props.changed", JsonSerializer.SerializeToElement(
                placement.EnumerateArray().Select(record => record.GetProperty("propId").GetString()!).ToArray()))]);
    }

    private static CommandPlan HandleWorldPropsRegister(GameCommand command, RuntimeCommandContext context)
    {
        var itemIds = command.Payload.GetProperty("itemIds").EnumerateArray()
            .Select(item => item.GetString()!)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var items = ReadCustodyItems(context.State);
        var existing = items.Select(item => item["itemId"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var added = itemIds.Where(id => !existing.Contains(id))
            .Select(id => (JsonNode)new JsonObject
            {
                ["itemId"] = id,
                ["custodyOwnerId"] = "world",
                ["condition"] = new JsonObject()
            })
            .ToArray();
        if (added.Length == 0)
        {
            // Registration is idempotent: a loaded session keeps the ownership
            // the player actually left behind.
            return new CommandPlan(Effects: []);
        }

        var next = new JsonArray(items.Select(item => (JsonNode?)item.DeepClone()).ToArray());
        foreach (var item in added)
        {
            next.Add(item);
        }

        return new CommandPlan(
            Effects: [new StateEffect(StateEffectOperation.Set, CustodyStore.DefaultStateKey,
                JsonSerializer.SerializeToElement(next))],
            Events: [new("world.custody.registered", JsonSerializer.SerializeToElement(new { itemIds = added.Select(item => item["itemId"]!.GetValue<string>()).ToArray() }))]);
    }

    private static List<JsonObject> ReadCustodyItems(JsonElement state)
    {
        if (!state.TryGetProperty(CustodyStore.DefaultStateKey, out var stored) || stored.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return stored.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object)
            .Select(item => JsonNode.Parse(item.GetRawText())!.AsObject())
            .ToList();
    }

    /// <summary>
    /// Merges one placement record into the deviation map. Only the fields the
    /// caller actually supplies are written, so a "held" transition can be
    /// recorded without inventing a world position for the prop.
    /// </summary>
    private static JsonElement WritePlacement(JsonElement state, JsonElement placement)
    {
        var props = state.TryGetProperty(WorldPropsStateKey, out var stored) && stored.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(stored.GetRawText())!.AsObject()
            : new JsonObject();
        foreach (var record in placement.EnumerateArray())
        {
            var propId = record.GetProperty("propId").GetString()!;
            var entry = props[propId] as JsonObject ?? new JsonObject();
            foreach (var field in record.EnumerateObject())
            {
                if (field.Name == "propId")
                {
                    continue;
                }

                entry[field.Name] = JsonNode.Parse(field.Value.GetRawText());
            }

            props[propId] = entry;
        }

        return JsonSerializer.SerializeToElement(props);
    }

    /// <summary>
    /// EX01/EX02/EX03/EX05 state entry point for the world. Ownership and, when
    /// given, the placement deviation land in one atomic dispatch.
    /// </summary>
    public async Task<bool> DispatchWorldCustodyAsync(JsonNode operations, JsonNode? placement = null,
        string claimOwnerId = "act1-exploration")
    {
        var session = SessionIdentity;
        if (session is null)
        {
            return false;
        }

        var payload = new JsonObject
        {
            ["operations"] = operations,
            ["claimOwnerId"] = claimOwnerId
        };
        if (placement is not null)
        {
            payload["placement"] = placement;
        }

        var result = await session.DispatchAsync(new GameCommand(
            $"world.custody:{Interlocked.Increment(ref _interactionSequence):D8}",
            "world.custody",
            JsonSerializer.SerializeToElement(payload)));
        if (!ReferenceEquals(session, SessionIdentity)) return false;
        if (result.Status == CommandStatus.Committed)
        {
            QueueRuntimeStateChanged();
        }

        return result.Status == CommandStatus.Committed;
    }

    /// <summary>
    /// Records props results that do not move ownership - a tool use, a cleared
    /// snow volume. Cosmetic player tracks stay out of this: SnowTrampleField
    /// keeps its own session-only contract.
    /// </summary>
    public Task<bool> DispatchWorldPropsAsync(JsonNode placement) =>
        CommitWorldPropsAsync(placement, refreshWorld: true);

    internal Task<bool> FlushWorldPropsAsync(JsonArray placement) =>
        CommitWorldPropsAsync(placement, refreshWorld: true, skipUnchanged: true);

    private async Task<bool> CommitWorldPropsAsync(JsonNode placement, bool refreshWorld, bool skipUnchanged = false)
    {
        var session = SessionIdentity;
        if (session is null)
        {
            return false;
        }

        var payload = JsonSerializer.SerializeToElement(new JsonObject { ["placement"] = placement });
        if (skipUnchanged && MatchesWorldProps(SelectWorldProps(), payload.GetProperty("placement"))) return true;
        var result = await session.DispatchAsync(new GameCommand(
            $"world.props:{Interlocked.Increment(ref _interactionSequence):D8}",
            "world.props", payload));
        if (!ReferenceEquals(session, SessionIdentity)) return false;
        if (refreshWorld && result.Status == CommandStatus.Committed)
        {
            QueueRuntimeStateChanged();
        }

        return result.Status == CommandStatus.Committed;
    }

    // Mirror WritePlacement's merge. Missing keys (including explicit nulls)
    // still require a commit. Unrelated fields on the same prop are preserved.
    private static bool MatchesWorldProps(JsonElement props, JsonElement placement)
    {
        foreach (var record in placement.EnumerateArray())
        {
            if (!props.TryGetProperty(record.GetProperty("propId").GetString()!, out var saved)
                || saved.ValueKind != JsonValueKind.Object) return false;
            foreach (var field in record.EnumerateObject())
                if (!field.NameEquals("propId") && (!saved.TryGetProperty(field.Name, out var value)
                        || !JsonElement.DeepEquals(value, field.Value))) return false;
        }
        return true;
    }

    /// <summary>
    /// Registers the authored carryable set with the ownership layer. Called
    /// once when the connected world builds; idempotent across loads.
    /// </summary>
    public async Task RegisterWorldItemsAsync(IEnumerable<string> itemIds)
    {
        var session = SessionIdentity;
        if (session is null)
        {
            return;
        }

        var result = await session.DispatchAsync(new GameCommand(
            $"world.props.register:{Interlocked.Increment(ref _interactionSequence):D8}",
            "world.props.register",
            JsonSerializer.SerializeToElement(new { itemIds = itemIds.ToArray() })));
        if (!ReferenceEquals(session, SessionIdentity)) return;
        if (result.Status == CommandStatus.Committed)
        {
            QueueRuntimeStateChanged();
        }
    }

    private async Task ReconcileQuestsAsync(RuntimeKernel? expectedSession = null)
    {
        var session = expectedSession ?? SessionIdentity;
        if (session is null || !ReferenceEquals(session, SessionIdentity))
        {
            return;
        }

        await _questCoordinator.ReconcileAsync(
            session,
            prefix => $"{prefix}:{Interlocked.Increment(ref _interactionSequence):D8}");
        if (ReferenceEquals(session, SessionIdentity))
        {
            ReconcileQuestCapabilitySessions(session);
        }
    }

    private void ReconcileQuestCapabilitySessions(RuntimeKernel? expectedSession = null)
    {
        var session = expectedSession ?? _kernel;
        if (session is null || !ReferenceEquals(session, _kernel) || _questCapabilities is null)
        {
            return;
        }

        var runtime = session.CaptureSnapshot();
        _questCapabilities.Reconcile(runtime.State, runtime.Claims);
    }

    private void PresentRuntimeEvents(IEnumerable<GameEvent> events, RuntimeKernel session)
    {
        if (!ReferenceEquals(session, SessionIdentity)) return;
        foreach (var gameEvent in events)
        {
            if (gameEvent.Type == "vocabulary.learned" && _firstVocabularySources is { } sources)
            {
                var word = JsonString(gameEvent.Payload, "wordId");
                var source = JsonString(gameEvent.Payload, "sourceId");
                if (word.Length > 0 && source.Length > 0) sources.TryAdd(word, source);
            }
            else if (gameEvent.Type == "runtime.audio.requested"
                && GetTree().GetFirstNodeInGroup("audio_cue_ui") is AudioCueUi audioCueUi)
            {
                var assetId = gameEvent.Payload.GetProperty("assetId").GetString()
                    ?? throw new InvalidOperationException("Audio request event is missing assetId.");
                audioCueUi.Present(_content.ResolveAudio(assetId, $"runtime-event:{gameEvent.Sequence}"));
            }
            else if (gameEvent.Type == "photoworlds.photo.acquired" && !IsPhotoBookProjectionDeferred
                && GetNodeOrNull<ExplorationFeedbackUi>("ExplorationFeedback") is { } exploration)
            {
                var photoId = gameEvent.Payload.GetProperty("photoId").GetString();
                var photo = PhotoBookPhotos().FirstOrDefault(item => item.PhotoId == photoId);
                if (photo is not null) exploration.QueuePhotoAcquired(session, photo.PhotoId, photo.Title);
            }
        }
    }

    private void ResetAudioCuePresentation()
    {
        CancelRinatPresentation();
        UiFoley.StopWorld(GetTree());
        if (GetTree().GetFirstNodeInGroup("audio_cue_ui") is AudioCueUi audioCueUi)
        {
            audioCueUi.ResetPresentation();
        }
    }

    private void AttachAudioCueUi()
    {
        if (_audioCueUi is not null || !IsInsideTree()) return;
        _audioCueUi = GetTree().GetFirstNodeInGroup("audio_cue_ui") as AudioCueUi;
        if (_audioCueUi is not null) _audioCueUi.CueStarted += OnAudioCueStarted;
    }

    private void OnAudioCueStarted(string assetId)
    {
        if (assetId == "urman.chapter1:asset/audio-rinat-interruption")
            CallDeferred(nameof(CommitRinatIntervention));
    }

    private bool HasActiveMainMenu() => MainMenuUi.AnyUndismissed(GetTree());

    internal bool CanPresentRinatIntervention(object session) => IsInsideTree()
        && ReferenceEquals(session, SessionIdentity) && CurrentZoneId == "kara_urman_night"
        && ActiveSceneId == "urman.chapter1:scene/forest" && !HasActiveMainMenu()
        && _audioCueUi?.LastStartedAssetId == "urman.chapter1:asset/audio-rinat-interruption";

    internal void CancelRinatPresentation()
    {
        _rinatPresentationGeneration++;
        _rinatInterventionPendingSession = null;
        _rinatInterventionAuthorizedSession = null;
        if (IsInsideTree()) RinatPresencePresentation.Current(GetTree())?.CancelIntervention();
    }

    private async void CommitRinatIntervention()
    {
        const string actionId = "urman.chapter1:interaction/forest-rinat-intervention";
        // A reset/load clears LastStartedAssetId before this deferred callback.
        if (_audioCueUi?.LastStartedAssetId != "urman.chapter1:asset/audio-rinat-interruption"
            || !IsInteractionAvailable(actionId)) return;
        var session = SessionIdentity;
        if (session is null || ReferenceEquals(session, _rinatInterventionPendingSession)) return;
        if (!CanPresentRinatIntervention(session)) return;
        var generation = _rinatPresentationGeneration;
        _rinatInterventionPendingSession = session;
        try
        {
            var presentation = RinatPresencePresentation.Current(GetTree());
            if (presentation is null)
            {
                GD.PushError("Rinat's finale requires his visible scene presentation.");
                return;
            }
            if (!await presentation.PresentRinatInterventionAsync(session)
                || generation != _rinatPresentationGeneration || !CanPresentRinatIntervention(session)) return;
            // A cue-start callback is not an experienced intervention. Let the
            // actual stop gesture and authored voice/caption finish before the
            // rule and hard cut can commit, including after a mid-scene load.
            while (_audioCueUi?.IsPresenting == true)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (generation != _rinatPresentationGeneration || !CanPresentRinatIntervention(session)) return;
            }
            if (generation != _rinatPresentationGeneration || !CanPresentRinatIntervention(session)) return;
            _rinatInterventionAuthorizedSession = session;
            if (await DispatchInteractionAsync(actionId) && ReferenceEquals(session, SessionIdentity))
                await SaveCheckpointAsync(force: true);
        }
        catch (Exception exception)
        {
            GD.PushError("Rinat's intervention presentation failed: " + exception);
        }
        finally
        {
            if (generation == _rinatPresentationGeneration)
            {
                if (ReferenceEquals(session, _rinatInterventionAuthorizedSession)) _rinatInterventionAuthorizedSession = null;
                if (ReferenceEquals(session, _rinatInterventionPendingSession)) _rinatInterventionPendingSession = null;
            }
        }
    }

    private void ReplayIncompleteFinale()
    {
        if (ActiveSceneId != "urman.chapter1:scene/forest"
            || !IsInteractionAvailable("urman.chapter1:interaction/forest-rinat-intervention")) return;
        AttachAudioCueUi();
        // Reconstruct presentation from authored data after loading mid-scene;
        // never reapply onEnter state effects or replay an already completed ending.
        foreach (var effect in _content.RequireScene(ActiveSceneId).OnEnter.EnumerateArray())
            if (effect.GetProperty("op").GetString() == "audio.request")
                _audioCueUi?.Present(_content.ResolveAudio(effect.GetProperty("assetId").GetString()!, "restored-finale"));
    }

    private CapabilityHost CreateCapabilities(IReadOnlyList<CapabilitySessionSnapshot>? snapshots = null)
    {
        var host = new CapabilityHost(new CapabilityRegistry([new OldPcCapabilityProvider(_content.OldPcDescriptors())]));
        var snapshot = snapshots?.SingleOrDefault(item => item.CapabilityInstanceId == OldPcInstanceId);
        host.Create(
            OldPcInstanceId,
            OldPcCapabilityProvider.Protocol,
            "1.0.0",
            JsonSerializer.SerializeToElement(new { moduleId = OldPcCapabilityProvider.ModuleId }),
            snapshot);
        host.Start(OldPcInstanceId);
        return host;
    }

    private void ReplaceKernel(RuntimeKernel kernel)
    {
        PhotoVisitPreparationCancelled = false;
        CancelQueuedForcedCheckpoint();
        _checkpointAfterLadder = false;
        _kernel?.Dispose();
        _kernel = kernel;
        _firstVocabularySources = null;
        _lastCheckpointScene = null;
    }

    private void ReplaceCapabilities(CapabilityHost capabilities)
    {
        _capabilities?.Dispose();
        _capabilities = capabilities;
    }

    private FirstPersonController? FindPlayer() =>
        GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;

    private static CommandPlan HandleWorldInteraction(GameCommand command, RuntimeCommandContext context)
    {
        var interactionId = command.Payload.GetProperty("interactionId").GetString()
            ?? throw new InvalidOperationException("Interaction ID is missing.");
        return new(
            Effects:
            [
                new(StateEffectOperation.Set, "lastInteraction", JsonSerializer.SerializeToElement(interactionId)),
                new(StateEffectOperation.Increment, "interactionCount", Delta: 1)
            ],
            Events:
            [
                new("world.interaction.completed", JsonSerializer.SerializeToElement(new { interactionId }))
            ]);
    }

    private static CommandPlan HandleOldPcPassthrough(GameCommand command, RuntimeCommandContext context) => new(
        Events: [new(command.Type, command.Payload.Clone())]);

    private static CommandPlan HandleOldPcOpen(GameCommand command, RuntimeCommandContext context)
    {
        var documentId = command.Payload.GetProperty("documentId").GetString()!;
        // Use the same ordered transaction as the physical document reader:
        // declared source facts first, then authored effects and the open event.
        // Replacing knowledge from the original snapshot after PlanEffects erased
        // facts created by openEffects (including both source-return read facts).
        var documentEffects = command.Payload.GetProperty("knowledgeRefs").EnumerateArray()
            .Select(item => JsonSerializer.SerializeToElement(new
            {
                op = "knowledge.set-status", knowledgeId = item.GetString()!, status = "confirmed"
            })).ToList();
        if (command.Payload.TryGetProperty("openEffects", out var openEffects))
            documentEffects.AddRange(openEffects.EnumerateArray().Select(item => item.Clone()));
        documentEffects.Add(JsonSerializer.SerializeToElement(new { op = "document.open", documentId }));
        var planned = ContentRuleEngine.PlanEffects(JsonSerializer.SerializeToElement(documentEffects), context.State);
        var events = planned.Events.ToList();
        events.Add(new("oldpc.document.opened", command.Payload.Clone()));
        return new(
            Effects: planned.Effects,
            Events: events);
    }

    private static bool WasDocumentOpened(JsonElement state, string documentId) =>
        state.TryGetProperty("presentation", out var presentation)
        && presentation.TryGetProperty("openedDocumentIds", out var opened)
        && opened.EnumerateArray().Any(item => item.GetString() == documentId);

    private CommandPlan HandleOldPcSave(GameCommand command, RuntimeCommandContext context)
    {
        var documentId = command.Payload.GetProperty("documentId").GetString()!;
        // Check again at the runtime transaction boundary: UI availability is
        // not evidence that this source was actually accessible and opened.
        var source = _content.RequireOldPcDocument(documentId);
        if (!source.AccessConditions.All(condition => ContentRuleEngine.Evaluate(condition, context.State))
            || !WasDocumentOpened(context.State, documentId))
            return new CommandPlan(Rejection: new("oldpc-unread-source", "Сначала откройте доступный документ."));
        var journal = JsonNode.Parse(context.State.GetProperty("journal").GetRawText())!.AsArray();
        if (!journal.OfType<JsonObject>().Any(item => item["entryId"]?.GetValue<string>() == documentId))
        {
            journal.Add(new JsonObject { ["entryId"] = documentId, ["sourceId"] = documentId });
        }

        return new(
            Effects: [new(StateEffectOperation.Set, "journal", JsonSerializer.SerializeToElement(journal))],
            Events: [new("oldpc.document.saved", command.Payload.Clone())]);
    }

}
