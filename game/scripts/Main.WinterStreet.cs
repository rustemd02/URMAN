using Godot;

namespace Urman.Godot;

public partial class Main
{
    private Task<Resource?>? _streetRequest;
    private Act1ConnectedWorld? _street;
    internal bool CanChangeVillageLook => _street is not null || ConnectedWorld is { IsBuilt: true };
    private FirstPersonController? _streetPlayer;
    private Vector3[] _streetVehicles = [];
    private readonly List<Resource> _streetResources = new();

    internal void PreloadWinterStreet()
    {
        // The player can change the light in the menu before committing.
        // A cache baked for a different lighting selection cannot be shared.
        if (!WinterStreetCache.Enabled || !WinterStreetCache.Current()) return;
        _streetRequest = LoadStreetGeometryAsync();
    }

    private async Task<Resource?> LoadStreetGeometryAsync()
    {
        var generation = System.Threading.Interlocked.Increment(ref _photoSceneRequestSequence);
        var tree = GetTree();
        bool Current() => IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
            && _connectedWorld is null;
        try
        {
            // A single binary scene loads its external textures serially. Let
            // Godot decode independent leaf textures concurrently, keeping
            // subthreads off for the graph itself (godotengine/godot#118185).
            var textures = ResourceLoader.GetDependencies(WinterStreetCache.ScenePath)
                .Select(d => d.Split("::")[^1])
                .Where(path => path.StartsWith("res://assets/", StringComparison.Ordinal)
                    && Path.GetExtension(path) is ".png" or ".jpg" or ".webp")
                .Distinct(StringComparer.Ordinal).ToArray();
            var resources = new List<Resource>(textures.Length);
            int next = 0;
            async Task LoadTexturesAsync()
            {
                // Continuations all run on the SceneTree thread.
                while (Current() && next < textures.Length)
                {
                    var path = textures[next++];
                    if (await PreloadPhotoResourceAsync(path, "Texture2D", generation,
                        tree, Current, _ => { }) is { } texture) resources.Add(texture);
                }
            }
            await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => LoadTexturesAsync()));
            if (!Current()) return null;
            GD.Print($"winter-street-textures|count={resources.Count}|msec={Time.GetTicksMsec()}");
            var packed = await PreloadPhotoResourceAsync(WinterStreetCache.ScenePath, "PackedScene",
                generation, tree, Current, _ => { });
            GC.KeepAlive(resources);
            return packed;
        }
        catch (Exception error)
        {
            GD.PushWarning($"Winter street preload failed: {error.Message}");
            return null;
        }
    }

    internal async Task<bool> EnterWinterStreetAsync(RuntimeBridge bridge, FirstPersonController player)
    {
        var request = _streetRequest;
        _streetRequest = null;
        if (request is null || _connectedWorld is not null || _zoneHost.GetChildCount() != 0
            || !Act1WorldLayout.TryGetWorldSpawn("village_day", "arrival", out var spawn)) return false;
        try
        {
            if (await request is not PackedScene packed) return false;
            GD.Print($"winter-street-loaded|msec={Time.GetTicksMsec()}");
            var street = new Act1ConnectedWorld { Name = "ArrivalStreet", DeferBuildOnReady = true };
            _street = street;
            _zoneHost.AddChild(street);
            street.MountWinterStreet(packed, bridge);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var feet = spawn.Position;
            using var query = PhysicsRayQueryParameters3D.Create(feet + Vector3.Up * 2f, feet - Vector3.Up * 2f,
                1u, new global::Godot.Collections.Array<Rid> { player.GetRid() });
            using var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0 || hit["normal"].AsVector3().Y < .7f)
                throw new InvalidDataException("Arrival street has no walkable surface.");
            feet.Y = hit["position"].AsVector3().Y + .05f;
            if (!player.CanStandAt(feet)) throw new InvalidDataException("Arrival street is obstructed.");
            player.ApplyZoneSpawn(feet, spawn.YawDegrees);
            LastSpawnYawDegrees = spawn.YawDegrees;
            ActiveZoneScenePath = ZoneScenes["village_day"];
            bridge.SetWorldLocation("village_day", "arrival");
            (GetTree().GetFirstNodeInGroup("ambient_audio") as AmbientAudioDirector)?
                .SetZone("village_day", "arrival", physicalShelter: false);
            _hasLoadedInitialZone = true;
            _streetVehicles = street.StreetVehicles;
            _streetPlayer = player;
            GD.Print($"winter-street-mounted|floor={feet.Y:F3}|msec={Time.GetTicksMsec()}");
            _ = PreloadStreetDestinationAsync(street);
            return true;
        }
        catch (Exception error)
        {
            GD.PushWarning($"Winter street rejected, using full world: {error.Message}");
            RetireStreet();
            return false;
        }
    }

    // Stream assets on the engine loader while walking, in small batches.
    // The consumer builds scene nodes only on the main thread.
    private async Task PreloadStreetDestinationAsync(Act1ConnectedWorld street)
    {
        var tree = GetTree();
        var generation = System.Threading.Interlocked.Increment(ref _photoSceneRequestSequence);
        bool Current() => ReferenceEquals(street, _street) && IsInstanceValid(this) && IsInsideTree();
        try
        {
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            foreach (var paths in StyleBenchmarkInteriorFactory.BuildResourcePaths()
                .Distinct(StringComparer.Ordinal).Chunk(3))
            {
                if (!Current()) return;
                var loaded = await Task.WhenAll(paths.Select(path => PreloadPhotoResourceAsync(path,
                    "", generation, tree, Current, _ => { })));
                if (!Current()) return;
                _streetResources.AddRange(loaded.OfType<Resource>());
                await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }
            if (Current()) GD.Print($"winter-street-prefetched|resources={_streetResources.Count}");
        }
        catch (Exception error) { if (Current()) GD.PushWarning($"House prefetch: {error.Message}"); }
    }

    private void RetireStreet()
    {
        _streetRequest = null;
        _streetPlayer = null;
        _streetVehicles = [];
        if (_street is not { } street) return;
        _street = null;
        // QueueFree alone would leave both footprints in the physics space and
        // both companions in the scene groups until the end of the frame.
        _zoneHost.RemoveChild(street);
        // Clear RID overrides while the materials are still alive. Some of
        // these meshes are shared with the next zone (godotengine/godot#85817).
        foreach (var node in street.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            if (node is not MeshInstance3D mesh) continue;
            for (var i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); ++i)
                if (mesh.GetSurfaceOverrideMaterial(i) is not null) mesh.SetSurfaceOverrideMaterial(i, null);
            mesh.MaterialOverride = null;
            mesh.MaterialOverlay = null;
        }
        street.QueueFree();
    }

    internal async Task<bool> ExpandStreetAsync()
    {
        if (_street is null) return true;
        if (_streetPlayer is not { ModalOpen: false } player || _zoneSwitchBusy) return false;
        var pose = player.CapturePortableTransform();
        if (!await SwitchZoneAsync("village_day", "arrival")) return false;
        player.ApplyPortableTransform(pose);
        return true;
    }

    // The caller owns the loading screen, transition lock and final placement.
    // The save owner deliberately hides SessionIdentity until physical recovery.
    internal async Task<bool> PrepareConnectedWorldAsync(string zoneId, Func<bool> current,
        Action<Act1ConnectedWorld.VillageStage>? reportStage = null)
    {
        bool Current() => IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion() && current();
        if (!Current()) return false;
        if (!EnableAct1ConnectedWorld || !Act1WorldLayout.ContainsZone(zoneId) || _connectedWorld is not null)
            return true;

        var tree = GetTree();
        var started = Time.GetTicksUsec();
        RetireBeforeVillageBuild();
        // QueueFree must retire the old physics bodies and scene groups before
        // new construction. A late cancellation must never publish this world.
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (!Current()) return false;
        var world = new Act1ConnectedWorld
        {
            Name = Act1WorldLayout.ConnectedWorldRootName,
            DeferBuildOnReady = true, ProcessMode = ProcessModeEnum.Disabled
        };
        try
        {
            using var presentation = new StagedWorldPresentation(tree, world);
            _zoneHost.AddChild(world);
            _ = world.PrefetchCanteenTexturesAsync();
            var stage = Act1ConnectedWorld.VillageStage.Interiors;
            ulong[]? stageUsec = null;
            ulong suspendUsec = 0;
            if (OS.IsStdOutVerbose())
            {
                stageUsec = new ulong[Enum.GetValues<Act1ConnectedWorld.VillageStage>().Length];
                reportStage += value => stage = value;
            }
            using var jobs = world.BuildJobs(reportStage).GetEnumerator();
            var frameStart = Time.GetTicksUsec();
            ulong worst = 0, waitUsec = 0;
            int count = 0, yields = 0, worstIndex = 0;
            var worstStep = "none";
            while (true)
            {
                var jobStart = Time.GetTicksUsec();
                using (Act1ConnectedWorld.InvariantNameScope())
                {
                    if (!jobs.MoveNext()) break;
                    jobs.Current();
                }
                var suspendStart = stageUsec is null ? 0UL : Time.GetTicksUsec();
                presentation.SuspendPending();
                count++;
                var now = Time.GetTicksUsec();
                if (stageUsec is not null)
                {
                    // Iterators can build geometry while advancing to the next job.
                    stageUsec[(int)stage] += suspendStart - jobStart;
                    suspendUsec += now - suspendStart;
                }
                if (now - jobStart > worst)
                {
                    worst = now - jobStart;
                    worstIndex = count;
                    worstStep = jobs.Current.Method.Name;
                }
                if (now - frameStart < 32000) continue;
                await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                if (!Current() || !IsInstanceValid(world) || !world.IsInsideTree() || world.IsQueuedForDeletion()) return false;
                yields++;
                frameStart = Time.GetTicksUsec();
                waitUsec += frameStart - now;
            }
            if (!Current()) return false;
            var publish = Time.GetTicksUsec();
            presentation.Publish();
            world.ActivateStagedBuild();
            if (world.GetZoneInstance("village_day") is StyleBenchmarkZone village)
                village.AttachNivaStopTargetToConnectedFleet();
            world.ProcessMode = ProcessModeEnum.Inherit;
            _connectedWorld = world;
            var finished = Time.GetTicksUsec();
            var breakdown = stageUsec is null ? string.Empty : $"|suspend_usec={suspendUsec}" +
                string.Concat(stageUsec.Select((elapsed, index) =>
                    $"|{((Act1ConnectedWorld.VillageStage)index).ToString().ToLowerInvariant()}_usec={elapsed}"));
            GD.Print($"village-build-ready|zone={zoneId}|jobs={count}|yields={yields}|wall_usec={finished - started}|worst_job_usec={worst}|publish_usec={finished - publish}|worst_job={worstIndex}|step={worstStep}|wait_usec={waitUsec}{breakdown}");
            return true;
        }
        catch (Exception error)
        {
            // A retry through AddChild can swallow the same failure in _Ready
            // and expose a partial village as a successful Continue.
            GD.PushError($"Village preparation failed before entering {zoneId}: {error}");
            return false;
        }
        finally
        {
            _streetResources.Clear();
            if (!ReferenceEquals(world, _connectedWorld) && IsInstanceValid(world))
            {
                world.GetParent()?.RemoveChild(world);
                world.QueueFree();
            }
        }
    }

    private void CheckStreetBoundary()
    {
        if (_streetPlayer is not { ModalOpen: false } player || _zoneSwitchBusy) return;
        var feet = player.GlobalPosition;
        if (!WinterStreetCache.Outside(feet))
        {
            foreach (var vehicle in _streetVehicles)
                if (feet.DistanceSquaredTo(vehicle) < 16f) { _ = ExpandStreetAsync(); return; }
            _street?.UpdateConversationFacing();
            return;
        }
        _ = ExpandStreetAsync();
    }
}
