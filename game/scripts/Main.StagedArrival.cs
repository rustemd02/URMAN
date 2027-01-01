using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Core.Persistence;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Main
{
    private object? _arrivalStageSession;
    private Act1ConnectedWorld? _arrivalBuildingWorld;
    private System.Threading.Tasks.Task<Resource?[]>? _arrivalHousePreload;
    private readonly List<Resource> _arrivalHouseResources = new();
    private ulong _arrivalHousePreloadStartedAt;

    private IEnumerator<Action>? _arrivalJobs;
    private string? _arrivalFailure;
    private ulong _arrivalCabinFrame = ulong.MaxValue;
    private bool _arrivalYieldCabinFrame;
    private DirectionalLight3D? _arrivalApproachSun;
    private ulong _arrivalPublishedPhysics;
    private bool _arrivalPublished, _arrivalPlaced;
    private int _arrivalJobCount, _arrivalOverruns;
    private ulong _arrivalCpuUsec, _arrivalWorstUsec;
    private StagedWorldPresentation? _arrivalPresentation;

    private bool IsCurrentArrivalStage(object expectedSession) => IsInsideTree()
        && ReferenceEquals(_arrivalStageSession, expectedSession)
        && _fullGameRouteBridge is { } bridge && GodotObject.IsInstanceValid(bridge)
        && ReferenceEquals(bridge.SessionIdentity, expectedSession)
        && !bridge.IsPhotoWorldPresentationDeferred && bridge.ActiveSceneId == NivaArrivalSceneId;

    private bool ReserveStagedArrival(RuntimeBridge.FullGamePhotoWorldRouteProjection projection, RuntimeBridge bridge)
    {
        if (_arrivalStageSession is not null)
        {
            if (IsCurrentArrivalStage(projection.SessionIdentity)) return true;
            CancelStagedArrival();
        }
        if (projection.ActiveSceneId != NivaArrivalSceneId || bridge.IsDebugSession
            || bridge.IsPhotoWorldPresentationDeferred || !IsMountedW01()
            || _lastFullGameRouteScene != PrologueSceneId
            || !ReferenceEquals(_lastFullGameRouteSession, projection.SessionIdentity)) return false;
        _arrivalStageSession = projection.SessionIdentity;
        _arrivalCabinFrame = ulong.MaxValue;
        _arrivalFailure = null;
        bridge.SetWorldLocation("village_day", "arrival");
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
            player.SetSessionTransition(true);
        GD.Print("arrival-stage-reserved: live prologue -> niva; awaiting real cabin");
        return true;
    }

    internal bool TryBeginStagedArrival(object expectedSession) => IsCurrentArrivalStage(expectedSession);

    internal void NotifyStagedArrivalCabinReady(object expectedSession, DirectionalLight3D? approachSun)
    {
        if (!IsCurrentArrivalStage(expectedSession) || _arrivalCabinFrame != ulong.MaxValue) return;
        _arrivalApproachSun = approachSun;
        _arrivalCabinFrame = Engine.GetProcessFrames();
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
            player.SetSessionTransition(true);
        GD.Print("arrival-cabin-ready: real visual/camera/approach mounted; village jobs may follow");
    }

    internal void ReportStagedArrivalCabinFailure(object expectedSession, string reason)
    {
        if (!IsCurrentArrivalStage(expectedSession) || _arrivalFailure is not null) return;
        FailStagedArrival(new InvalidOperationException($"The arrival cabin could not be mounted: {reason}"));
    }

    internal bool TryGetStagedArrivalSaveTransform(object expectedSession, out PlayerTransform transform)
    {
        transform = null!;
        if (!IsCurrentArrivalStage(expectedSession) || _arrivalFailure is not null
            || !Act1WorldLayout.TryGetWorldSpawn("village_day", "arrival", out var spawn)) return false;
        var position = spawn.Position;
        position.Y = Mathf.Max(position.Y, AgentBAct1HeightField.CollisionGround(position.X, position.Z) + .05f);
        transform = new PlayerTransform(new(position.X, position.Y, position.Z), new(0, spawn.YawDegrees, 0));
        return true;
    }

    internal string? ArrivalVillageFailure(object expectedSession) =>
        IsCurrentArrivalStage(expectedSession) ? _arrivalFailure : null;

    internal bool ArrivalVillageReady(object expectedSession)
    {
        if (!IsCurrentArrivalStage(expectedSession) || !_arrivalPublished || _arrivalFailure is not null
            || Engine.GetPhysicsFrames() < _arrivalPublishedPhysics + 3
            || _connectedWorld is not { IsBuilt: true, VehicleFleet: { } fleet }) return false;
        if (fleet.ProjectionFailure is { } failure)
        {
            FailStagedArrival(new InvalidOperationException(failure));
            return false;
        }
        return !fleet.PlacementValidationDeferred;
    }

    internal bool CompleteStagedArrivalPlacement(object expectedSession)
    {
        if (!IsCurrentArrivalStage(expectedSession)) return false;
        if (_arrivalPlaced) return true;
        if (!ArrivalVillageReady(expectedSession)
            || !TryGetStagedArrivalSaveTransform(expectedSession, out var portable)
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return false;
        var feet = new Vector3((float)portable.Position.X, (float)portable.Position.Y, (float)portable.Position.Z);
        using var query = PhysicsRayQueryParameters3D.Create(feet + Vector3.Up * 2f, feet - Vector3.Up * 2f, 1u,
            new global::Godot.Collections.Array<Rid> { player.GetRid() });
        using var hit = player.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0 || hit["normal"].AsVector3().Y < .7f)
        {
            FailStagedArrival(new InvalidOperationException("Arrival standing place has no walkable floor."));
            return false;
        }
        feet.Y = hit["position"].AsVector3().Y + .05f;
        if (!player.CanStandAt(feet))
        {
            FailStagedArrival(new InvalidOperationException("Arrival standing place is obstructed."));
            return false;
        }
        player.ApplyZoneSpawn(feet, (float)portable.RotationDegrees.Y);
        player.Velocity = Vector3.Zero;
        LastSpawnYawDegrees = (float)portable.RotationDegrees.Y;
        ActiveZoneScenePath = ZoneScenes["village_day"];
        _hasLoadedInitialZone = true;
        _lastFullGameRouteSession = expectedSession;
        _lastFullGameRouteScene = NivaArrivalSceneId;
        _arrivalPlaced = true;
        // The cabin still owns camera, input and its transition hold.
        return true;
    }

    public override void _Process(double delta)
    {
        CheckStreetBoundary();
        if (_arrivalStageSession is not { } session) return;
        if (!IsCurrentArrivalStage(session)) { CancelStagedArrival(); return; }
        _arrivalPresentation?.SuspendPending();
        if (_arrivalFailure is not null || _arrivalPublished || _arrivalCabinFrame == ulong.MaxValue
            || Engine.GetProcessFrames() <= _arrivalCabinFrame + 2
            || MainMenuUi.AnyUndismissed(GetTree())
            || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
            || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }) return;
        // Consume one playable frame, even if a menu intervened. Never wait
        // for a draw signal while the window is hidden or rendering is suspended.
        if (_arrivalYieldCabinFrame)
        {
            _arrivalYieldCabinFrame = false;
            return;
        }
        try
        {
            if (_arrivalJobs is null)
            {
                // The fully rendered cabin owns the view before its old forest retires.
                foreach (var child in _zoneHost.GetChildren()) RetireWorldPresentation(child);
                _mountedW01 = null;
                _arrivalBuildingWorld = new Act1ConnectedWorld
                {
                    Name = Act1WorldLayout.ConnectedWorldRootName,
                    DeferBuildOnReady = true, ProcessMode = ProcessModeEnum.Disabled
                };
                _arrivalPresentation = new StagedWorldPresentation(GetTree(), _arrivalBuildingWorld);
                _zoneHost.AddChild(_arrivalBuildingWorld);
                _arrivalJobs = _arrivalBuildingWorld.BuildJobs().GetEnumerator();
                // Both clinic rooms and the street shell instantiate the same kit.
                // Hold its PackedScene until the street is published.
                var paths = StyleBenchmarkInteriorFactory.BuildResourcePaths()
                    .Append(StyleBenchmarkZone.FapClinicKitScenePath).Distinct(StringComparer.Ordinal).ToArray();
                var generation = System.Threading.Interlocked.Increment(ref _photoSceneRequestSequence);
                var tree = GetTree();
                // Reuse the same engine-token ownership and abandoned-request
                // cleanup as photo scene loading; no second request registry.
                _arrivalHousePreloadStartedAt = Time.GetTicksUsec();
                _arrivalHousePreload = System.Threading.Tasks.Task.WhenAll(paths.Select(path =>
                    PreloadPhotoResourceAsync(path, "", generation, tree,
                        () => IsCurrentArrivalStage(session) && _arrivalFailure is null, _ => { })));
                GD.Print($"arrival-house-resources-requested|count={paths.Length}");
            }
            // Native threaded I/O progresses while the real cabin keeps rendering
            // and accepting its own input. Never block Get, spin no-op jobs, or
            // advance the incomplete world while a required source is still loading.
            if (_arrivalHousePreload is { } preload)
            {
                if (!preload.IsCompleted) return;
                var resources = preload.GetAwaiter().GetResult();
                if (resources.Any(resource => resource is null))
                    throw new InvalidOperationException("A required household resource could not be prepared.");
                _arrivalHouseResources.AddRange(resources.Select(resource => resource!));
                _arrivalHousePreload = null;
                GD.Print($"arrival-house-resources-ready|count={resources.Length}|wait_wall_usec={Time.GetTicksUsec() - _arrivalHousePreloadStartedAt}");
            }
            // Cooperative budget; the measured worst job includes MoveNext and
            // native resource calls. A single overrun is visible, never called bounded.
            // Spend more of the frame only while a cut is waiting for this village.
            var budgetUsec = GetParent() is Act1DemoRoot ride && ride.WaitingForArrival(session)
                ? 16_000UL : 8_000UL;
            var frameStart = Time.GetTicksUsec();
            do
            {
                var started = Time.GetTicksUsec();
                bool next;
                using (Act1ConnectedWorld.InvariantNameScope())
                {
                    next = _arrivalJobs.MoveNext();
                    if (next) _arrivalJobs.Current();
                }
                _arrivalPresentation!.SuspendPending();
                var elapsed = Time.GetTicksUsec() - started;
                _arrivalCpuUsec += elapsed;
                _arrivalWorstUsec = Math.Max(_arrivalWorstUsec, elapsed);
                if (next) _arrivalJobCount++;
                if (elapsed > 25000 && (_arrivalOverruns++ < 20 || elapsed >= 200000))
                    GD.Print($"arrival-build-overrun|job={_arrivalJobCount}|usec={elapsed}|step={(next ? _arrivalJobs.Current.Method.Name : "finish")}");
                if (!next) { PublishStagedArrival(); break; }
                // A 35 ms job plus the cabin's ~14 ms is already a 20 FPS frame.
                if (elapsed >= 35_000) _arrivalYieldCabinFrame = true;
            } while (Time.GetTicksUsec() - frameStart < budgetUsec && IsCurrentArrivalStage(session));
        }
        catch (Exception error) { FailStagedArrival(error); }
    }

    private void PublishStagedArrival()
    {
        var publishStarted = Time.GetTicksUsec();
        _arrivalJobs?.Dispose();
        _arrivalJobs = null;
        _arrivalPresentation!.Publish();
        _arrivalPresentation = null;
        _connectedWorld = _arrivalBuildingWorld!;
        _connectedWorld.SetActiveLogicalZone("village_day");
        // AgentBSun is live now, while placing the fleet needs several more
        // physics ticks. The camera keeps its own fog until placement succeeds.
        if (_arrivalApproachSun is { } approachSun && GodotObject.IsInstanceValid(approachSun))
            approachSun.Visible = false;
        _arrivalApproachSun = null;
        _connectedWorld.ActivateStagedBuild();
        if (_connectedWorld.GetZoneInstance("village_day") is StyleBenchmarkZone village)
            village.AttachNivaStopTargetToConnectedFleet();
        _connectedWorld.ProcessMode = ProcessModeEnum.Inherit;
        _arrivalPublishedPhysics = Engine.GetPhysicsFrames();
        _arrivalPublished = true;
        var publishUsec = Time.GetTicksUsec() - publishStarted;
        _arrivalCpuUsec += publishUsec;
        _arrivalWorstUsec = Math.Max(_arrivalWorstUsec, publishUsec);
        GD.Print($"arrival-build-publish|usec={publishUsec}");
        GD.Print($"arrival-build-ready|jobs={_arrivalJobCount}|cpu_usec={_arrivalCpuUsec}|worst_job_usec={_arrivalWorstUsec}");
    }

    private void FailStagedArrival(Exception error)
    {
        _arrivalFailure = error.Message;
        _arrivalHousePreload = null;
        _arrivalHouseResources.Clear();
        _arrivalJobs?.Dispose();
        _arrivalJobs = null;
        _arrivalPresentation?.SuspendPending();
        _arrivalPresentation?.Dispose();
        _arrivalPresentation = null;
        if (!_arrivalPublished && _arrivalBuildingWorld is { } world && GodotObject.IsInstanceValid(world)) world.QueueFree();
        GD.PushError($"Staged village construction failed; cabin/menu remain available: {error}");
    }

    private void CancelStagedArrival()
    {
        _arrivalJobs?.Dispose(); _arrivalJobs = null;
        _arrivalPresentation?.Dispose();
        _arrivalPresentation = null;
        if (!_arrivalPublished && _arrivalBuildingWorld is { } world && GodotObject.IsInstanceValid(world)) world.QueueFree();
        _arrivalBuildingWorld = null; _arrivalStageSession = null; _arrivalFailure = null;
        _arrivalApproachSun = null;
        _arrivalHousePreload = null;
        _arrivalHouseResources.Clear();
        _arrivalPublished = _arrivalPlaced = false; _arrivalCabinFrame = ulong.MaxValue;
        _arrivalYieldCabinFrame = false;
        _arrivalJobCount = _arrivalOverruns = 0; _arrivalCpuUsec = _arrivalWorstUsec = 0;
    }

    // A drive, cold Continue and a photo return all build the same village.
    // Keep each unfinished instance out of gameplay and the render scenario
    // until its final job. Discarding a build never republishes its nodes.
    private sealed class StagedWorldPresentation : IDisposable
    {
        private readonly List<Node> _newNodes = new();
        private readonly List<(Node Node, StringName Group)> _groups = new();
        private readonly List<(Node Node, Node.ProcessModeEnum Mode)> _modes = new();
        private readonly HashSet<VisualInstance3D> _visuals = new();
        private readonly List<(Node Node, bool Paused)> _audio = new();
        private readonly List<WorldEnvironment> _environments = new();

        private readonly Act1ConnectedWorld _world;
        private readonly SceneTree _tree;
        private bool _watching = true;

        public StagedWorldPresentation(SceneTree tree, Act1ConnectedWorld world)
        {
            _tree = tree;
            _world = world;
            tree.NodeAdded += OnNodeAdded;
            world.TreeExiting += Dispose;
        }

        private void OnNodeAdded(Node node)
        {
            if (ReferenceEquals(node, _world) || _world.IsAncestorOf(node))
                _newNodes.Add(node);
        }

        public void SuspendPending()
        {
            foreach (var node in _newNodes)
            {
                if (!GodotObject.IsInstanceValid(node)) continue;
                foreach (var group in node.GetGroups())
                {
                    if (group.ToString().StartsWith('_')) continue;
                    _groups.Add((node, group));
                    node.RemoveFromGroup(group);
                }
                if (!ReferenceEquals(node, _world) && node.ProcessMode != Node.ProcessModeEnum.Inherit)
                {
                    _modes.Add((node, node.ProcessMode));
                    node.ProcessMode = Node.ProcessModeEnum.Inherit;
                }
                if (node is VisualInstance3D visual && visual.IsInsideTree()
                    && _world.IsAncestorOf(visual))
                {
                    // Godot 4.7 Forward+ can retain stale light/geometry pairs when
                    // live Layers change (godotengine/godot#121989). Detach the RID
                    // instead: authored masks and IsVisibleInTree stay authoritative.
                    // Reparenting enters the world again and emits NodeAdded again;
                    // detach on every such event, while retaining only one publish entry.
                    _visuals.Add(visual);
                    RenderingServer.InstanceSetScenario(visual.GetInstance(), default);
                }
                if (node is WorldEnvironment environment) _environments.Add(environment);
                switch (node)
                {
                    case AudioStreamPlayer audio: _audio.Add((audio, audio.StreamPaused)); audio.StreamPaused = true; break;
                    case AudioStreamPlayer3D audio: _audio.Add((audio, audio.StreamPaused)); audio.StreamPaused = true; break;
                    case AudioStreamPlayer2D audio: _audio.Add((audio, audio.StreamPaused)); audio.StreamPaused = true; break;
                }
            }
            _newNodes.Clear();
            // Existing environment nodes can be reprojected by later build jobs.
            foreach (var environment in _environments)
                if (GodotObject.IsInstanceValid(environment)) environment.Environment = null;
        }

        public void Publish()
        {
            SuspendPending();
            Dispose();
            foreach (var (node, group) in _groups) if (GodotObject.IsInstanceValid(node)) node.AddToGroup(group);
            foreach (var (node, mode) in _modes) if (GodotObject.IsInstanceValid(node)) node.ProcessMode = mode;
            foreach (var visual in _visuals)
                if (GodotObject.IsInstanceValid(visual) && visual.IsInsideTree() && !visual.IsQueuedForDeletion()
                    && _world.IsAncestorOf(visual))
                    // Do not set visibility: retired/hidden pieces keep the exact
                    // visibility already projected by their Node3D owners.
                    RenderingServer.InstanceSetScenario(visual.GetInstance(), visual.GetWorld3D().Scenario);
            foreach (var (node, paused) in _audio)
                if (GodotObject.IsInstanceValid(node))
                    switch (node)
                    {
                        case AudioStreamPlayer audio: audio.StreamPaused = paused; break;
                        case AudioStreamPlayer3D audio: audio.StreamPaused = paused; break;
                        case AudioStreamPlayer2D audio: audio.StreamPaused = paused; break;
                    }
        }

        public void Dispose()
        {
            if (!_watching) return;
            _watching = false;
            if (GodotObject.IsInstanceValid(_tree)) _tree.NodeAdded -= OnNodeAdded;
            if (GodotObject.IsInstanceValid(_world)) _world.TreeExiting -= Dispose;
        }
    }
}
