using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Urman.Studio.Core.Storage;

namespace Urman.Godot;

// Development only: URMAN_VIEW_CAPTURE=<output dir> with
// URMAN_VIEW_POINTS="name:x,y,z>tx,ty,tz;..." saves one still per viewpoint from
// a free camera in the village and quits. Unset, it does nothing.
// Optional authored manifest res://content/world/visual_checkpoints.v1.json binds a frame
// name to atmosphere state and, for protected comparison jobs, one requested graphics
// preset. It reuses URMAN_VIEW_POINTS rather than extending station transport.
public partial class Act1DemoRoot
{
    // Development only: URMAN_WALK_PROBE="Building;x,y,z;yawDegrees;seconds;action" puts the real
    // player controller at a building-local point, holds move_forward and prints where it ends up.
    // Optional sixth field is look pitch for capturing the visible body in motion.
    private async void DevWalkProbeBoot()
    {
        var spec = System.Environment.GetEnvironmentVariable("URMAN_WALK_PROBE");
        if (string.IsNullOrEmpty(spec)) return;
        var district = _winterRequested;
        if (district)
        {
            // Studio starts the real session. Wait until both the entrance
            // and its collision owners have changed neighbourhoods.
            for (int i=0; i<1800 && !OnWinterRoad; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!OnWinterRoad) { GD.PushError("Winter district did not open."); GetTree().Quit(1); return; }
        }
        else if (System.Environment.GetEnvironmentVariable("URMAN_START") == "newgame")
        {
            // Let DevNewGameBoot own selection, physical placement and dismissal.
            while (IsInsideTree() && !_playerSessionSelected)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        else
        {
            for (var frame = 0; frame < 900 && !(MainMenuVisible && _main is not null && _player is not null); frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            _mainMenu?.Dismiss();
            _mainMenu = null;
        }
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        foreach (var leg in spec.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = leg.Split(';');
            var building = _main!.FindChild(parts[0], true, false) as Node3D;
            var n = parts[1].Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var yaw = float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
            var seconds = double.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture);
            var action = parts.Length > 4 ? parts[4] : "move_forward";
            _player!.SetSessionTransition(false);
            _player.SetModalOpen(false);
            var start = building!.ToGlobal(new Vector3(n[0], n[1], n[2]));
            _player.ApplyZoneSpawn(start, building.RotationDegrees.Y + yaw);
            if (parts.Length > 5)
                _player.ApplySmokeLook(float.Parse(parts[5], System.Globalization.CultureInfo.InvariantCulture), building.RotationDegrees.Y + yaw);
            if (DisplayServer.GetName() != "headless") DisplayServer.WindowMoveToForeground();
            for (var frame = 0; frame < 20; frame++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (_pauseMenu?.IsOpen == true) _pauseMenu.Resume();
            if (district && building is VehicleController)
                GD.Print($"walk-probe-view: action={action} target={_player.PeekRayTarget()?.InteractionId} seated={_player.VehicleControlled} vehicle={building.GlobalPosition}");
            Input.ActionPress(action);
            var elapsed = 0d;
            while (elapsed < seconds || _player.SessionTransitionActive)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                if (!_player.SessionTransitionActive) elapsed += GetPhysicsProcessDeltaTime();
            }
            Input.ActionRelease(action);
            var local = building.ToLocal(_player.GlobalPosition);
            GD.Print($"walk-probe-view: focus={DisplayServer.WindowIsFocused()} pause={_pauseMenu?.IsOpen} preset={GraphicsQuality.Preset} scale={GetViewport().Scaling3DScale} fov={GetViewport().GetCamera3D()?.Fov}");
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            GD.Print(string.Format(ci, "walk-probe: {0} start=({1},{2},{3}) yaw={4} floorY={5:0.00} startGlobal={6} -> local=({7:0.00},{8:0.00},{9:0.00}) global={10}",
                parts[0], n[0], n[1], n[2], yaw, building.GlobalPosition.Y, start, local.X, local.Y, local.Z, _player.GlobalPosition));
        }
        if (district)
        {
            ToggleWinterDistrict();
            for (int i=0; i<6; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        RequestOrderlyShutdown();
    }

    private static readonly JsonSerializerOptions ViewJsonOptions = new() { WriteIndented = true };

    // The authored checkpoint manifest is repo-side evidence: it carries the atmosphere
    // profile per frame so the existing station transport (capture -> URMAN_VIEW_POINTS) can
    // photograph states that no zone owns. Absent, every frame keeps today's zone default.
    private const string VisualCheckpointManifestPath = "res://content/world/visual_checkpoints.v1.json";
    private const int StudioCapturePngLimit = 16 * 1024 * 1024;
    private string? _devViewCaptureRequestedGraphicsPreset;
    private bool _devViewCaptureGraphicsPresetApplied;
    private string _devViewCaptureGraphicsPresetApplyStatus = "not-requested";
    private string? _studioCaptureRunId;
    private int? _studioCaptureProcessId;

    private sealed record ViewSideResult(string Space, Node3D? Owner, Vector3 World);

    // Atmosphere and graphics requests are optional: absent fields preserve the existing
    // zone/default capture path and unrequested graphics comparisons.
    private sealed record VisualCheckpoint(
        string Id,
        string Spec,
        string? Profile,
        string? Subject,
        string? ZoneId,
        string? GraphicsPreset);

    private sealed record ViewPoint(
        string Name,
        string Spec,
        string CameraSpace,
        Node3D? CameraOwner,
        Vector3 CameraWorld,
        string TargetSpace,
        Node3D? TargetOwner,
        Vector3 TargetWorld,
        string? Profile = null,
        string? Subject = null);

    private async void DevViewCaptureBoot()
    {
        var studioRunId = System.Environment.GetEnvironmentVariable("URMAN_STUDIO_CAPTURE_RUN");
        var dir = System.Environment.GetEnvironmentVariable("URMAN_VIEW_CAPTURE") ?? "";
        var points = System.Environment.GetEnvironmentVariable("URMAN_VIEW_POINTS") ?? "";
        if (studioRunId is not null)
        {
            var validationFailure = ValidateStudioCaptureRequest(studioRunId, dir, points);
            if (validationFailure is not null)
            {
                GD.PushError($"Studio view capture refused: {validationFailure} No frame was written.");
                GetTree().Quit(1);
                return;
            }
            _studioCaptureRunId = studioRunId;
            _studioCaptureProcessId = OS.GetProcessId();
            GD.Print($"studio-view-capture: runId={_studioCaptureRunId} pid={_studioCaptureProcessId}");
        }
        else if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(points)) return;
        var zone = System.Environment.GetEnvironmentVariable("URMAN_VIEW_ZONE");
        // Resolve a requested graphics profile before InitializeDemo arms its startup
        // performance guard. This path is inert unless the existing protected view-capture
        // transport supplied both its output and point list.
        var checkpoints = LoadVisualCheckpoints(out var manifestFailure);
        if (checkpoints is null)
        {
            GD.PushError($"View capture refused: {manifestFailure} No frame was written.");
            GetTree().Quit(1);
            return;
        }
        _devViewCaptureRequestedGraphicsPreset = ResolveRequestedGraphicsPreset(points, checkpoints, out var graphicsFailure);
        if (graphicsFailure is not null)
        {
            GD.PushError($"View capture refused: {graphicsFailure} No frame was written.");
            GetTree().Quit(1);
            return;
        }
        if (_devViewCaptureRequestedGraphicsPreset is not null
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") != "1")
        {
            GD.PushError("View capture refused: checkpoint graphicsPreset requires a protected native capture.");
            GetTree().Quit(1);
            return;
        }
        for (var frame = 0; frame < 900 && !(MainMenuVisible && _main is not null && _player is not null); frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var selectedZones = points.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => checkpoints.GetValueOrDefault(entry.Split(':', 2)[0])?.ZoneId ?? zone)
            .Concat(string.IsNullOrEmpty(zone) ? Array.Empty<string?>() : new[] { zone })
            .Distinct(StringComparer.Ordinal).ToArray();
        if (selectedZones.Length > 1)
        {
            GD.PushError("View capture refused: one job cannot mix zone-bound and unbound checkpoints or conflicting requested zones. No frame was written.");
            GetTree().Quit(1);
            return;
        }
        zone = selectedZones.SingleOrDefault();
        if (!string.IsNullOrEmpty(zone))
        {
            if (System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") != "1"
                || !await StartDebugZoneAsync(zone, "default"))
            {
                GD.PushError($"View capture refused: protected debug zone '{zone}' unavailable.");
                GetTree().Quit(1);
                return;
            }
        }
        var meshInstances = GetTree().Root.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Where(mesh => mesh.Mesh is not null).ToArray();
        var shaderInstanceCandidates = meshInstances.Count(mesh =>
        {
            for (var surface = 0; surface < mesh.Mesh!.GetSurfaceCount(); surface++)
                if (mesh.GetActiveMaterial(surface) is ShaderMaterial { Shader: { } shader }
                    && shader.Code.Contains("instance uniform", StringComparison.Ordinal))
                    return true;
            return false;
        });
        var shaderInstanceBufferSize = ProjectSettings
            .GetSetting("rendering/limits/global_shader_variables/buffer_size").AsInt64();
        GD.Print($"shader-instance-budget: meshes={meshInstances.Length} candidates={shaderInstanceCandidates} bufferSize={shaderInstanceBufferSize}");
        // VIS-111: control views keep FOV 70 for before/after comparability, but a
        // capture can also take the player's own camera FOV (gameplay baseline 75 or
        // the player's setting) or an explicit value; the source is written per frame.
        var viewFov = 70f;
        var viewFovSource = "control-view-default";
        var fovSpec = System.Environment.GetEnvironmentVariable("URMAN_VIEW_FOV");
        if (!string.IsNullOrEmpty(fovSpec))
        {
            if (fovSpec == "player")
            {
                viewFov = (float)_player!.CaptureSettings().FieldOfView;
                viewFovSource = "player-camera";
            }
            else if (float.TryParse(fovSpec, System.Globalization.NumberStyles.Float,
                         System.Globalization.CultureInfo.InvariantCulture, out var explicitFov)
                     && explicitFov is >= 40f and <= 100f)
            {
                viewFov = explicitFov;
                viewFovSource = "explicit";
            }
            else
            {
                GD.PushError($"View capture refused: URMAN_VIEW_FOV='{fovSpec}' is neither 'player' nor a number in 40..100.");
                GetTree().Quit(1);
                return;
            }
        }
        // VIS-039: optional diagnostic decomposition for "light vs form" pairs —
        // neutral grey albedo and/or no fog. Capture-only; written into each frame.
        var diagnostic = System.Environment.GetEnvironmentVariable("URMAN_DIAGNOSTIC_VIEW") ?? "";
        if (diagnostic is not ("" or "neutral" or "no-fog" or "neutral-no-fog"))
        {
            GD.PushError($"View capture refused: URMAN_DIAGNOSTIC_VIEW='{diagnostic}' is not neutral, no-fog or neutral-no-fog.");
            GetTree().Quit(1);
            return;
        }
        // A frame is evidence only when its subject is known, so every point is bound
        // before the first PNG; an unknown or doubled owner stops the run instead of
        // silently becoming world space.
        var plan = new List<ViewPoint>();
        foreach (var entry in points.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (ResolveViewPoint(entry, out var point) is { } failure)
            {
                GD.PushError($"View capture refused: {failure} Point '{entry}' wrote no frame.");
                GetTree().Quit(1);
                return;
            }
            if (BindVisualCheckpoint(point!, checkpoints, out var bound) is { } checkpointFailure)
            {
                GD.PushError($"View capture refused: {checkpointFailure} Point '{entry}' wrote no frame.");
                GetTree().Quit(1);
                return;
            }
            plan.Add(bound!);
        }
        if (plan.Count == 0)
        {
            GD.PushError("View capture refused: URMAN_VIEW_POINTS contained no point entries.");
            GetTree().Quit(1);
            return;
        }
        try
        {
            System.IO.Directory.CreateDirectory(dir);
        }
        catch (System.Exception error)
        {
            GD.PushError($"View capture refused: output directory '{dir}' is not usable: {error.Message}.");
            GetTree().Quit(1);
            return;
        }
        _mainMenu?.Dismiss();
        _mainMenu = null;
        _player!.SetModalOpen(true);
        var camera = new Camera3D { Name = "DevViewCamera", Fov = viewFov, Far = GetViewport().GetCamera3D()?.Far ?? 160f };
        camera.SetMeta("fovSource", viewFovSource);
        camera.SetMeta("diagnosticView", diagnostic);
        if (diagnostic.Contains("neutral", StringComparison.Ordinal)) PainterlyMaterialLibrary.SetDiagnosticNeutral(true);
        var showPlayer = System.Environment.GetEnvironmentVariable("URMAN_VIEW_SHOW_PLAYER") == "1";
        _player.SetCaptureBodyHidden(!showPlayer);
        camera.SetMeta("playerBodyHidden", !showPlayer);
        _main!.AddChild(camera);
        camera.MakeCurrent();
        var frames = new JsonArray();
        var phaseApplied = false;
        foreach (var point in plan)
        {
            if (!string.IsNullOrEmpty(zone) && _main!.ConnectedWorld?.ActiveZoneId != zone)
            {
                GD.PushError($"View capture refused: presented zone '{_main.ConnectedWorld?.ActiveZoneId}' differs from requested '{zone}'. Point '{point.Name}' wrote no frame.");
                GetTree().Quit(1);
                return;
            }
            // The authored state is applied before the camera settles, so the frame that is
            // saved is the frame the profile produced. A row without a profile leaves the
            // zone default untouched, and the override is released as soon as the batch
            // reaches an unrowed frame, so a capture with no manifest behaves as before.
            if (point.Profile is not null || phaseApplied)
            {
                if (_main!.ConnectedWorld is not { } world || !world.ApplyCapturePhase(point.Profile))
                {
                    GD.PushError($"View capture refused: atmosphere profile '{point.Profile ?? "zone default"}' could not be applied for point '{point.Name}'. Point '{point.Name}' wrote no frame.");
                    GetTree().Quit(1);
                    return;
                }
                phaseApplied = point.Profile is not null;
            }
            // This capture-only comparison changes two H019 roof overrides in
            // memory; ordinary gameplay and the imported GLB remain untouched.
            var sourceRoofOverrides = new List<(MeshInstance3D Mesh, int Surface, Material? Painted)>();
            if (point.Name.StartsWith("h019_source_", StringComparison.Ordinal))
            {
                if (System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") != "1"
                    || point.CameraOwner?.Name != "MainStreetEastNeighborFacade")
                {
                    GD.PushError("H019 source-material comparison requires a protected run and its exact facade camera owner.");
                    GetTree().Quit(1);
                    return;
                }
                var roofs = point.CameraOwner.FindChildren("*", nameof(MeshInstance3D), true, false)
                    .OfType<MeshInstance3D>().Where(mesh => mesh.Name == "DwellingFacade_Roof_LOD0" || mesh.Name == "DwellingFacade_RoofSnow_LOD0").ToArray();
                if (roofs.Length != 2 || roofs.Any(mesh => mesh.Mesh is null || mesh.MaterialOverride is not null
                    || Enumerable.Range(0, mesh.Mesh.GetSurfaceCount()).Any(surface => mesh.GetSurfaceOverrideMaterial(surface) is null)))
                {
                    GD.PushError("H019 source-material comparison requires exactly two roof meshes with surface overrides only.");
                    GetTree().Quit(1);
                    return;
                }
                foreach (var roof in roofs)
                    for (var surface = 0; surface < roof.Mesh!.GetSurfaceCount(); surface++)
                    {
                        sourceRoofOverrides.Add((roof, surface, roof.GetSurfaceOverrideMaterial(surface)));
                        roof.SetSurfaceOverrideMaterial(surface, null);
                    }
            }
            // Zone switches re-apply the profile, so fog is cleared per point.
            if (diagnostic.Contains("no-fog", StringComparison.Ordinal) && GetViewport().World3D?.Environment is { } diagnosticEnvironment)
            {
                diagnosticEnvironment.FogEnabled = false;
                diagnosticEnvironment.VolumetricFogEnabled = false;
            }
            camera.GlobalPosition = point.CameraWorld;
            camera.LookAt(point.TargetWorld, Vector3.Up);
            DisplayServer.WindowMoveToForeground();
            camera.MakeCurrent();
            for (var frame = 0; frame < 20; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (_pauseMenu?.IsOpen == true) _pauseMenu.Resume();
            for (var frame = 0; frame < 150; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            string? pngSha256 = null;
            using (var image = GetViewport().GetTexture().GetImage())
            {
                var path = $"{dir}/{point.Name}.png";
                if (_studioCaptureRunId is null)
                {
                    if (image.SavePng(path) != Error.Ok)
                    {
                        GD.PushError($"View capture could not save '{point.Name}'.");
                        GetTree().Quit(1);
                        return;
                    }
                }
                else
                {
                    var png = image.SavePngToBuffer();
                    if (png.Length == 0 || png.Length > StudioCapturePngLimit)
                    {
                        GD.PushError($"Studio view capture refused: '{point.Name}' PNG is empty or exceeds 16 MiB.");
                        GetTree().Quit(1);
                        return;
                    }
                    try
                    {
                        using var file = new System.IO.FileStream(path, System.IO.FileMode.CreateNew,
                            System.IO.FileAccess.Write, System.IO.FileShare.Read);
                        file.Write(png);
                    }
                    catch (System.Exception error)
                    {
                        GD.PushError($"Studio view capture could not save '{point.Name}': {error.GetType().Name}.");
                        GetTree().Quit(1);
                        return;
                    }
                    pngSha256 = Convert.ToHexStringLower(SHA256.HashData(png));
                }
            }
            var metadata = ViewFrameMetadata(point, camera, zone);
            if (_studioCaptureRunId is { } captureRunId)
            {
                metadata["studioRunId"] = ViewText(captureRunId);
                metadata["studioProcessId"] = ViewNumber(_studioCaptureProcessId);
                metadata["pngSha256"] = ViewText(pngSha256);
            }
            foreach (var saved in sourceRoofOverrides)
                saved.Mesh.SetSurfaceOverrideMaterial(saved.Surface, saved.Painted);
            if (point.Name.StartsWith("h019_", StringComparison.Ordinal))
                metadata["h019MaterialMode"] = ViewText(sourceRoofOverrides.Count == 0 ? "graded-runtime" : "imported-source-roof-only");
            var payload = metadata.ToJsonString(ViewJsonOptions);
            frames.Add(JsonNode.Parse(payload)!);
            if (WriteViewJson($"{dir}/{point.Name}.json", payload) is { } sidecarError)
            {
                GD.PushError($"View capture refused: {sidecarError} Frame '{point.Name}' is not comparable evidence.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"view-capture: {point.Name} camera={GetViewport().GetCamera3D()?.Name} at={camera.GlobalPosition} zone={_main.ConnectedWorld?.ActiveZoneId} profile={ViewMeta(_main.ConnectedWorld?.GetNodeOrNull<Node3D>("Act1CoreWorldGreybox"), "unifiedAtmosphereProfile")} preset={GraphicsQuality.Preset} requestedPreset={_devViewCaptureRequestedGraphicsPreset ?? "none"} comparable={metadata["graphicsComparable"]?.ToString() ?? "null"} budget={GraphicsQuality.BudgetSnapshot()} scale={GetViewport().Scaling3DScale} fov={camera.Fov} focus={DisplayServer.WindowIsFocused()} pause={_pauseMenu?.IsOpen} drawCalls={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} frameMs={GetProcessDeltaTime()*1000:0.0}");
        }
        var summary = new JsonObject
        {
            ["engineVersion"] = ViewProbe(() => Engine.GetVersionInfo()["string"].AsString()),
            ["os"] = ViewProbe(() => OS.GetName()),
            ["osVersion"] = ViewProbe(() => System.Environment.OSVersion.ToString()),
            ["requestedZoneId"] = ViewText(zone),
            ["checkpointManifest"] = ViewText(VisualCheckpointManifestPath),
            ["checkpointRows"] = ViewNumber(checkpoints.Count),
            ["pointCount"] = ViewNumber(frames.Count),
            ["frames"] = frames
        };
        if (WriteViewJson($"{dir}/_capture-summary.json", summary.ToJsonString(ViewJsonOptions)) is { } summaryError)
        {
            GD.PushError($"View capture refused: {summaryError}");
            GetTree().Quit(1);
            return;
        }
        var tree = GetTree();
        await Tests.GodotSmokeCleanup.ReleaseAsync(this);
        QuitAfterViewCaptureAsync(tree);
    }

    // A graphics comparison is one explicit quality per complete capture job. Keep the
    // legacy/unbound camera workflow untouched when none of its selected rows asks for one.
    private static string? ResolveRequestedGraphicsPreset(
        string points,
        Dictionary<string, VisualCheckpoint> checkpoints,
        out string? failure)
    {
        failure = null;
        var entries = points.Split(';', StringSplitOptions.RemoveEmptyEntries);
        var requestedRows = entries
            .Select(entry =>
            {
                var separator = entry.IndexOf(':');
                return separator < 0 ? null : checkpoints.GetValueOrDefault(entry[..separator]);
            })
            .Where(checkpoint => checkpoint?.GraphicsPreset is not null)
            .ToArray();
        if (requestedRows.Length == 0) return null;

        string? requested = null;
        foreach (var entry in entries)
        {
            var separator = entry.IndexOf(':');
            if (separator <= 0)
            {
                failure = "a graphicsPreset comparison point must use the existing 'id:camera>target' syntax.";
                return null;
            }
            var id = entry[..separator];
            if (!checkpoints.TryGetValue(id, out var checkpoint) || checkpoint.GraphicsPreset is null)
            {
                failure = $"graphicsPreset comparison point '{id}' is unbound or has no graphicsPreset; a job cannot mix comparison rows with default/unbound points.";
                return null;
            }
            var coordinates = entry[(separator + 1)..];
            if (!System.String.Equals(checkpoint.Spec, coordinates, StringComparison.Ordinal))
            {
                failure = $"graphicsPreset checkpoint '{id}' is authored for '{checkpoint.Spec}', not '{coordinates}'.";
                return null;
            }
            if (requested is not null && !System.String.Equals(requested, checkpoint.GraphicsPreset, StringComparison.Ordinal))
            {
                failure = "one graphicsPreset comparison job cannot mix high and low checkpoints.";
                return null;
            }
            requested = checkpoint.GraphicsPreset;
        }
        return requested;
    }

    private void ApplyDevViewCaptureGraphicsPresetBeforeStartupGuard()
    {
        if (_devViewCaptureRequestedGraphicsPreset is not { } requested) return;
        if (System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") != "1")
        {
            _devViewCaptureGraphicsPresetApplyStatus = "skipped-unprotected-run";
            return;
        }

        if (_player is null)
            throw new InvalidOperationException("A checkpoint graphicsPreset was selected before the first-person controller loaded.");

        // Keep existing session-only safety modes intact. A capture request is never a reason
        // to undo safe mode or a rescue that another startup owner has already activated.
        if (!string.IsNullOrEmpty(_player.SessionGraphicsOverride))
        {
            _devViewCaptureGraphicsPresetApplyStatus = "skipped-session-override";
            GD.Print($"view-capture-graphics: requested={requested} applied=false effective={_player.GraphicsPreset} preferred={_player.GetMeta("graphicsPreferredPreset", "").AsString()} sessionOverride={_player.SessionGraphicsOverride} budget={GraphicsQuality.BudgetSnapshot()}");
            return;
        }

        var settings = _player.CaptureSettings();
        _player.ApplySettings(settings with { GraphicsPreset = requested });
        _devViewCaptureGraphicsPresetApplied = _player.GraphicsPreset == requested
            && string.IsNullOrEmpty(_player.SessionGraphicsOverride);
        _devViewCaptureGraphicsPresetApplyStatus = _devViewCaptureGraphicsPresetApplied
            ? "applied-through-player-settings"
            : "player-settings-readback-mismatch";
        GD.Print($"view-capture-graphics: requested={requested} applied={_devViewCaptureGraphicsPresetApplied.ToString().ToLowerInvariant()} effective={_player.GraphicsPreset} preferred={_player.GetMeta("graphicsPreferredPreset", "").AsString()} sessionOverride={_player.SessionGraphicsOverride ?? "none"} budget={GraphicsQuality.BudgetSnapshot()}");
    }

    /// <summary>
    /// Reads the optional authored checkpoint manifest. An empty result is normal and means
    /// every frame keeps its zone/default profile exactly as before this feature; a manifest
    /// that exists but cannot be read, or that names a profile the atmosphere data does not
    /// carry, is returned as a refusal reason so no PNG is written against unknown light.
    /// </summary>
    private static Dictionary<string, VisualCheckpoint>? LoadVisualCheckpoints(out string? failure)
    {
        failure = null;
        var rows = new Dictionary<string, VisualCheckpoint>(System.StringComparer.Ordinal);
        if (!global::Godot.FileAccess.FileExists(VisualCheckpointManifestPath)) return rows;
        var text = global::Godot.FileAccess.GetFileAsString(VisualCheckpointManifestPath);
        if (string.IsNullOrWhiteSpace(text))
        {
            failure = $"'{VisualCheckpointManifestPath}' is present but empty, so no checkpoint profile could be read.";
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schemaVersion", out var schema)
                || schema.ValueKind != JsonValueKind.Number
                || schema.GetInt32() != 1)
            {
                failure = $"'{VisualCheckpointManifestPath}' is not a schemaVersion 1 checkpoint manifest.";
                return null;
            }
            if (!root.TryGetProperty("points", out var points) || points.ValueKind != JsonValueKind.Array)
            {
                failure = $"'{VisualCheckpointManifestPath}' carries no 'points' array, so it binds no frame to a profile.";
                return null;
            }
            foreach (var row in points.EnumerateArray())
            {
                var id = ViewJsonText(row, "id");
                var spec = ViewJsonText(row, "spec");
                if (id is null || spec is null)
                {
                    failure = $"a checkpoint row in '{VisualCheckpointManifestPath}' needs both 'id' and 'spec'.";
                    return null;
                }
                if (!ViewFileNameSafe(id!))
                {
                    failure = $"'{id}' in '{VisualCheckpointManifestPath}' is not a safe frame name of 1..48 [A-Za-z0-9_-].";
                    return null;
                }
                if (spec!.Contains(':') || !spec.Contains('>'))
                {
                    failure = $"checkpoint '{id}' has spec '{spec}', which is not the 'camera>target' part of a URMAN_VIEW_POINTS entry.";
                    return null;
                }
                if (rows.ContainsKey(id!))
                {
                    failure = $"checkpoint '{id}' is authored twice in '{VisualCheckpointManifestPath}'.";
                    return null;
                }
                var zoneId = ViewJsonText(row, "zoneId");
                if (zoneId is not null && !Main.IsKnownZone(zoneId))
                {
                    failure = $"checkpoint '{id}' names unknown zone '{zoneId}'.";
                    return null;
                }
                string? graphicsPreset = null;
                if (row.TryGetProperty("graphicsPreset", out var graphicsPresetElement))
                {
                    if (graphicsPresetElement.ValueKind != JsonValueKind.String
                        || graphicsPresetElement.GetString() is not ("high" or "low"))
                    {
                        failure = $"checkpoint '{id}' has invalid graphicsPreset; only exact 'high' or 'low' values are supported.";
                        return null;
                    }
                    graphicsPreset = graphicsPresetElement.GetString();
                }
                rows.Add(id!, new VisualCheckpoint(id!, spec, ViewJsonText(row, "profile"), ViewJsonText(row, "subject"), zoneId, graphicsPreset));
            }
        }
        catch (System.Exception error)
        {
            failure = $"could not parse '{VisualCheckpointManifestPath}': {error.Message}.";
            return null;
        }

        // Every authored row is checked, not only the requested ones: the manifest is
        // repo-side evidence, and a typo in a profile id has to surface the moment the
        // file is loaded instead of turning a later frame into an unlabelled light.
        foreach (var row in rows.Values.Where(row => row.Profile is not null))
            if (!AtmosphereProfiles.Has(row.Profile!))
            {
                failure = $"checkpoint '{row.Id}' names atmosphere profile '{row.Profile}', "
                    + $"which is not authored in {AtmosphereProfiles.Path} (known profiles: "
                    + string.Join(", ", AtmosphereProfiles.Ids) + ").";
                return null;
            }
        return rows;
    }

    // A manifest row only decides the light for its own frame, and only when the camera the
    // job asked for is the camera the checkpoint was authored on: an id reused at different
    // coordinates would silently photograph another subject under a state label.
    private static string? BindVisualCheckpoint(
        ViewPoint point,
        Dictionary<string, VisualCheckpoint> checkpoints,
        out ViewPoint? bound)
    {
        bound = point;
        if (!checkpoints.TryGetValue(point.Name, out var checkpoint)) return null;
        var coordinates = point.Spec[(point.Spec.IndexOf(':') + 1)..];
        if (!System.String.Equals(checkpoint.Spec, coordinates, System.StringComparison.Ordinal))
            return $"checkpoint '{checkpoint.Id}' is authored for spec '{checkpoint.Spec}' but the job asked "
                + $"'{coordinates}'; the frame would not show the agreed subject.";
        bound = point with { Profile = checkpoint.Profile, Subject = checkpoint.Subject };
        return null;
    }

    private static string? ValidateStudioCaptureRequest(string runId, string? directory, string? points)
    {
        if (System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") != "1")
            return "the process is not running under eng/protected_run.py.";
        if (!StudioPlayRequest.IsValidRunId(runId))
            return "the Studio run ID is invalid.";
        if (string.IsNullOrWhiteSpace(points))
            return "URMAN_VIEW_POINTS is empty.";
        if (string.IsNullOrWhiteSpace(directory) || !System.IO.Path.IsPathFullyQualified(directory))
            return "URMAN_VIEW_CAPTURE must be an absolute run folder.";

        try
        {
            var gameProject = System.IO.Path.TrimEndingDirectorySeparator(
                System.IO.Path.GetFullPath(ProjectSettings.GlobalizePath("res://")));
            var repositoryRoot = System.IO.Directory.GetParent(gameProject)?.FullName;
            if (repositoryRoot is null) return "the game project has no repository parent.";

            var relativeRunFolder = $".urman-studio/runs/{runId}";
            StudioFileTransaction.EnsureNoLinks(repositoryRoot, relativeRunFolder, allowStudioMetadata: true);
            var expected = System.IO.Path.GetFullPath(System.IO.Path.Combine(repositoryRoot,
                ".urman-studio", "runs", runId));
            var actual = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(directory));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!string.Equals(actual, expected, comparison))
                return "URMAN_VIEW_CAPTURE must equal this run's .urman-studio/runs directory.";
            if (!System.IO.Directory.Exists(expected))
                return "the Studio run folder does not already exist.";
        }
        catch (System.Exception error)
        {
            return $"the Studio run folder failed path validation ({error.GetType().Name}).";
        }

        return null;
    }

    // Null means the point is bound to a real subject; any other value is the refusal reason.
    private string? ResolveViewPoint(string entry, out ViewPoint? point)
    {
        point = null;
        var separator = entry.IndexOf(':');
        if (separator < 0) return "the entry has no ':' between the frame name and the coordinates.";
        var name = entry[..separator];
        if (!ViewFileNameSafe(name)) return $"'{name}' is not a safe frame name of 1..48 [A-Za-z0-9_-].";
        var sides = entry[(separator + 1)..].Split('>');
        if (sides.Length != 2) return "the entry needs exactly one '>' between camera and target.";
        var cameraOwner = sides[0].Contains('@') ? sides[0][..sides[0].IndexOf('@')] : "";
        var targetText = sides[1].Contains('@') || cameraOwner.Length == 0 ? sides[1] : cameraOwner + "@" + sides[1];
        if (ViewSide(sides[0], out var camera) is { } cameraFailure) return cameraFailure;
        if (ViewSide(targetText, out var target) is { } targetFailure) return targetFailure;
        if ((camera!.World - target!.World).LengthSquared() < 1e-4f)
            return "camera and target coincide, so the frame would have no subject.";
        point = new ViewPoint(name, entry, camera.Space, camera.Owner, camera.World, target.Space, target.Owner, target.World);
        return null;
    }

    // "Building@x,y,z" points are in that building's local space (front = +Z) and must bind
    // to exactly one Node3D; bare coordinates stay the only world-space form.
    private string? ViewSide(string text, out ViewSideResult? result)
    {
        result = null;
        var at = text.IndexOf('@');
        var owner = at < 0 ? "" : text[..at];
        if (!ViewVector(at < 0 ? text : text[(at + 1)..], out var local))
            return $"'{text}' is not three finite comma-separated numbers.";
        if (owner.Length == 0)
        {
            result = new ViewSideResult("world", null, local);
            return null;
        }
        if (owner == "Ground")
        {
            var grounded = new Vector3(local.X, local.Y + Experiments.AgentBAct1.AgentBAct1HeightField.CollisionGround(local.X, local.Z), local.Z);
            result = new ViewSideResult("ground", null, grounded);
            return null;
        }
        var matches = _main!.FindChildren(owner, "", true, false).OfType<Node3D>().ToArray();
        if (matches.Length == 0)
            return $"no Node3D named '{owner}' exists under Main, and world-space fallback would frame a different subject.";
        if (matches.Length > 1)
            return $"'{owner}' binds to {matches.Length} nodes ({string.Join(", ", matches.Select(node => node.GetPath().ToString()))}); the owner must be unique.";
        var node = matches[0];
        result = new ViewSideResult($"node:{node.GetPath()}", node, node.ToGlobal(local));
        return null;
    }

    // Zone instances carry their logical id; an owner outside them belongs to the shared
    // exterior and frames a street view rather than another zone's presentation.
    private static string? ViewOwnerZone(Node3D? node)
    {
        for (var ancestor = node?.GetParent(); ancestor is not null; ancestor = ancestor.GetParent())
            if (ViewMeta(ancestor, "logicalZoneId") is { } zoneId)
                return zoneId;
        return null;
    }

    private JsonObject ViewFrameMetadata(ViewPoint point, Camera3D camera, string? requestedZone)
    {
        var viewport = GetViewport();
        var world = _main!.ConnectedWorld;
        var environmentNode = ViewFrameEnvironmentNode();
        var environment = environmentNode?.Environment;
        var playerPreset = _player?.GraphicsPreset;
        var preferredPreset = _player?.GetMeta("graphicsPreferredPreset", "").AsString();
        var sessionOverride = _player?.SessionGraphicsOverride;
        var comparable = _devViewCaptureRequestedGraphicsPreset is not null
            && _devViewCaptureGraphicsPresetApplied
            && string.IsNullOrEmpty(sessionOverride)
            && System.String.Equals(_devViewCaptureRequestedGraphicsPreset, GraphicsQuality.Preset, StringComparison.Ordinal)
            && System.String.Equals(_devViewCaptureRequestedGraphicsPreset, playerPreset, StringComparison.Ordinal);
        // The storm toggle has one caller (the first-night cutscene), so the running flag
        // is the only runtime authority for blizzard state; snow is read off its emitter.
        var snow = world?.GetNodeOrNull<CpuParticles3D>("Act1CoreWorldGreybox/AgentBExteriorWorld/AgentBSnow");
        var metadata = new JsonObject
        {
            ["metadataVersion"] = ViewNumber(2),
            ["engineVersion"] = ViewProbe(() => Engine.GetVersionInfo()["string"].AsString()),
            ["os"] = ViewProbe(() => OS.GetName()),
            ["point"] = ViewText(point.Name),
            ["spec"] = ViewText(point.Spec),
            ["cameraName"] = ViewText(camera.Name.ToString()),
            ["cameraPath"] = ViewText(camera.GetPath().ToString()),
            ["cameraPosition"] = ViewVector(camera.GlobalPosition),
            ["cameraTarget"] = ViewVector(point.TargetWorld),
            ["cameraForward"] = ViewVector(camera.GlobalTransform.Basis.Z * -1f),
            ["cameraSpace"] = ViewText(point.CameraSpace),
            ["targetSpace"] = ViewText(point.TargetSpace),
            ["cameraOwnerPath"] = ViewText(point.CameraOwner?.GetPath().ToString()),
            ["targetOwnerPath"] = ViewText(point.TargetOwner?.GetPath().ToString()),
            ["cameraOwnerZone"] = ViewText(ViewOwnerZone(point.CameraOwner)),
            ["targetOwnerZone"] = ViewText(ViewOwnerZone(point.TargetOwner)),
            ["fov"] = ViewNumber(camera.Fov),
            ["fovSource"] = ViewText(camera.GetMeta("fovSource", "").AsString()),
            ["diagnosticView"] = ViewText(camera.GetMeta("diagnosticView", "").AsString()),
            ["playerBodyHidden"] = ViewFlag(camera.GetMeta("playerBodyHidden", false).AsBool()),
            ["diagnosticNeutralScope"] = ViewText(PainterlyMaterialLibrary.DiagnosticNeutral ? "painterly-library" : null),
            ["near"] = ViewNumber(camera.Near),
            ["far"] = ViewNumber(camera.Far),
            ["viewportWidth"] = ViewNumber(viewport.GetVisibleRect().Size.X),
            ["viewportHeight"] = ViewNumber(viewport.GetVisibleRect().Size.Y),
            ["scaling3DScale"] = ViewNumber(viewport.Scaling3DScale),
            ["scaling3DMode"] = ViewText(viewport.Scaling3DMode.ToString()),
            ["graphicsPreset"] = ViewText(GraphicsQuality.Preset),
            ["graphicsRequestedPreset"] = ViewText(_devViewCaptureRequestedGraphicsPreset),
            ["graphicsEffectivePreset"] = ViewText(GraphicsQuality.Preset),
            ["playerGraphicsPreset"] = ViewText(playerPreset),
            ["graphicsPreferredPreset"] = ViewText(preferredPreset),
            ["graphicsSessionOverride"] = ViewText(sessionOverride),
            ["graphicsPresetApplyStatus"] = ViewText(_devViewCaptureGraphicsPresetApplyStatus),
            ["graphicsComparable"] = _devViewCaptureRequestedGraphicsPreset is null ? null : ViewFlag(comparable),
            ["graphicsBudget"] = ViewText(GraphicsQuality.BudgetSnapshot()),
            ["activeZoneId"] = ViewText(world?.ActiveZoneId),
            ["requestedZoneId"] = ViewText(requestedZone),
            // The manifest asks, the world answers: 'requestedProfile' is what the authored
            // checkpoint row named, 'atmosphereProfile' is what the core world actually
            // reports after the tune. They must agree for the frame to be state evidence.
            ["checkpointSubject"] = ViewText(point.Subject),
            ["requestedProfile"] = ViewText(point.Profile),
            ["atmosphereProfile"] = ViewText(ViewMeta(world?.GetNodeOrNull<Node3D>("Act1CoreWorldGreybox"), "unifiedAtmosphereProfile")),
            ["atmosphereOwner"] = ViewText(ViewMeta(world, "activeAtmosphereOwner")),
            ["studioPreviewProfile"] = ViewText(Act1ConnectedWorld.StudioPreviewProfile),
            ["environmentPath"] = ViewText(environmentNode?.GetPath().ToString()),
            ["tonemapMode"] = ViewText(environment?.TonemapMode.ToString()),
            ["fogEnabled"] = ViewFlag(environment?.FogEnabled),
            ["volumetricFogEnabled"] = ViewFlag(environment?.VolumetricFogEnabled),
            ["fogColor"] = ViewText(environment?.FogLightColor.ToHtml()),
            ["fogDensity"] = ViewNumber(environment?.FogDensity),
            ["snowActive"] = ViewFlag(snow is null ? null : snow.Emitting && snow.Visible),
            ["snowAmount"] = ViewNumber(snow?.Amount),
            ["blizzardActive"] = ViewFlag(_firstNightRunning),
            ["drawCalls"] = ViewNumber(Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)),
            ["renderHistogram"] = BuildRenderHistogram(camera),
            ["capturedUnixSeconds"] = ViewNumber(System.DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        };
        if (point.Name.StartsWith("h019_", StringComparison.Ordinal))
            metadata["h019RoofCensus"] = BuildH019RoofCensus(camera);
        if (point.Name is "babai_entry_door" or "babai_room_overview" or "babai_rug_detail"
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1")
            metadata["babaiRugMaterials"] = BabaiRugMaterialReadback();
        if (point.Name == "babai_porch_side_clear"
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1")
        {
            var deckRows = new JsonArray();
            foreach (var mesh in _main!.FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>().Where(mesh => mesh.Name == "HeroHouse_PorchDeck_LOD0" && mesh.Mesh is not null))
            {
                // Reuse the existing mesh/material census; this reads actual surfaces.
                var row = H019RoofMeshMetadata(mesh);
                var top = mesh.GetActiveMaterial(0) as ShaderMaterial;
                var textureValue = top?.GetShaderParameter("albedo_texture") ?? default;
                var texture = textureValue.VariantType == Variant.Type.Object ? textureValue.AsGodotObject() as Texture2D : null;
                row["topAuthoredUv"] = top is null ? null : ViewText(top.GetShaderParameter("authored_uv_texture").ToString());
                row["topTextureScale"] = top is null ? null : ViewText(top.GetShaderParameter("texture_scale").ToString());
                row["topAlbedoTexture"] = ViewText(texture?.ResourcePath);
                deckRows.Add(row);
            }
            metadata["babaiPorchDeckMaterials"] = deckRows;
        }
        if (point.Name.StartsWith("rinat_material_", StringComparison.Ordinal)
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1")
        {
            metadata["rinatSkinMaterials"] = RinatSkinMaterialReadback();
            metadata["rinatClothMaterials"] = RinatClothMaterialReadback();
        }
        if (point.Name.StartsWith("wind_material_", StringComparison.Ordinal)
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1")
        {
            var rows = new JsonArray();
            foreach (var mesh in _main!.FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>().Where(mesh => mesh.IsVisibleInTree() && mesh.Mesh is not null)
                .OrderBy(mesh => mesh.GlobalPosition.DistanceSquaredTo(camera.GlobalPosition)))
            {
                for (var surface = 0; surface < mesh.Mesh!.GetSurfaceCount(); surface++)
                {
                    if (mesh.GetActiveMaterial(surface) is not ShaderMaterial shader
                        || shader.GetShaderParameter("wind_sway").AsSingle() <= 0f) continue;
                    rows.Add(new JsonObject
                    {
                        ["nodePath"] = ViewText(mesh.GetPath().ToString()),
                        ["surface"] = ViewNumber(surface),
                        ["windEnabled"] = ViewText(shader.GetShaderParameter("wind_enabled").ToString()),
                        ["windSway"] = ViewNumber(shader.GetShaderParameter("wind_sway").AsSingle()),
                        ["lowQuality"] = ViewText(shader.GetShaderParameter("low_quality").ToString()),
                        ["lightingNormalBends"] = shader.Shader?.Code.Contains("NORMAL = normalize(bent_normal)", StringComparison.Ordinal),
                        ["castShadow"] = ViewText(mesh.CastShadow.ToString()),
                        ["globalTransform"] = ViewTransform(mesh.GlobalTransform)
                    });
                    if (rows.Count >= 8) break;
                }
                if (rows.Count >= 8) break;
            }
            metadata["windMaterialReadback"] = rows;
            metadata["capturedTicksMsec"] = ViewNumber(Time.GetTicksMsec());
        }
        if (point.Name.StartsWith("babai_corner_", StringComparison.Ordinal)
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1")
        {
            var rows = new JsonArray();
            foreach (var mesh in _main!.FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>().Where(mesh => mesh.IsVisibleInTree() && mesh.Mesh is not null
                    && mesh.Name.ToString().StartsWith("HeroHouse_CornerEnd", StringComparison.Ordinal))
                .OrderBy(mesh => mesh.GlobalPosition.DistanceSquaredTo(camera.GlobalPosition)).Take(4))
            {
                for (var surface = 0; surface < mesh.Mesh!.GetSurfaceCount(); surface++)
                {
                    if (mesh.GetActiveMaterial(surface) is not ShaderMaterial shader) continue;
                    var textureValue = shader.GetShaderParameter("albedo_texture");
                    var texture = textureValue.VariantType == Variant.Type.Object
                        ? textureValue.AsGodotObject() as Texture2D : null;
                    rows.Add(new JsonObject
                    {
                        ["nodePath"] = ViewText(mesh.GetPath().ToString()),
                        ["surface"] = ViewNumber(surface),
                        ["sourceMaterial"] = ViewText(mesh.Mesh.SurfaceGetMaterial(surface)?.ResourceName),
                        ["cutEnd"] = ViewText(shader.GetShaderParameter("cut_wood_end").ToString()),
                        ["authoredUv"] = ViewText(shader.GetShaderParameter("authored_uv_texture").ToString()),
                        ["lowQuality"] = ViewText(shader.GetShaderParameter("low_quality").ToString()),
                        ["albedoTexture"] = ViewText(texture?.ResourcePath)
                    });
                }
            }
            metadata["cornerLogMaterials"] = rows;
        }
        if (point.Name.StartsWith("babai_cupboard_", StringComparison.Ordinal)
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1")
        {
            var rows = new JsonArray();
            foreach (var mesh in _main!.FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>().Where(mesh => mesh.IsVisibleInTree() && mesh.Mesh is not null
                    && mesh.Name.ToString().StartsWith("HouseInterior_Cupboard", StringComparison.Ordinal)))
            {
                var row = H019RoofMeshMetadata(mesh);
                if (mesh.GetActiveMaterial(0) is ShaderMaterial shader)
                {
                    row["authoredUvTexture"] = shader.GetShaderParameter("authored_uv_texture").AsBool();
                    row["boundUvPigment"] = shader.GetShaderParameter("bound_uv_pigment").AsBool();
                    row["lowQuality"] = shader.GetShaderParameter("low_quality").AsBool();
                }
                rows.Add(row);
            }
            metadata["cupboardMaterialCensus"] = rows;
        }
        if (point.Name.StartsWith("niva_handbrake_", StringComparison.Ordinal)
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1")
        {
            if (point.CameraOwner is MeshInstance3D anchor
                && anchor.GetParent()?.GetParent() is VehicleController vehicle
                && vehicle.FindChild("ParkingBrakeLever", true, false) is Node3D lever)
                metadata["nivaHandbrakeState"] = new JsonObject
                {
                    ["parkingBrake"] = vehicle.ParkingBrake,
                    ["vehicleGlobalTransform"] = ViewTransform(vehicle.GlobalTransform),
                    ["cameraAnchorGlobalTransform"] = ViewTransform(anchor.GlobalTransform),
                    ["leverRotationDegrees"] = ViewVector(lever.RotationDegrees),
                    ["leverGlobalPosition"] = ViewVector(lever.GlobalPosition),
                    ["expectedRaisedXDegrees"] = VehicleVisualFactory.NivaParkingBrakeRaisedXDegrees,
                    ["proofScope"] = "Captured parked state and static lever pose; toggle motion is not measured."
                };
        }
        if (point.Name.StartsWith("zirat_", StringComparison.Ordinal)
            && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1")
        {
            var rows = new JsonArray();
            foreach (var mesh in _main!.FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>().Where(mesh => mesh.IsVisibleInTree() && mesh.Mesh is not null
                    && mesh.HasMeta("roadsideGroundingResidualMinClearance")))
            {
                var row = H019RoofMeshMetadata(mesh);
                foreach (var key in new[] { "roadsideGroundingResidualMinClearance",
                    "roadsideGroundingResidualMaxClearance", "roadsideGroundingSupportPointCount",
                    "roadsideGroundingAppliedShift" })
                    row[key] = ViewNumber(mesh.GetMeta(key).AsDouble());
                rows.Add(row);
            }
            metadata["roadsideGroundingResidualCensus"] = rows;
        }
        return metadata;
    }

    private JsonArray RinatClothMaterialReadback()
    {
        var rows = new JsonArray();
        var actor = _main!.FindChild("Act1People", true, false)?.GetNodeOrNull<Node3D>("Npc_rinat");
        if (actor is null) return rows;
        var animation = actor.FindChildren("*", nameof(AnimationPlayer), true, false)
            .OfType<AnimationPlayer>().FirstOrDefault();
        foreach (var mesh in actor.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Where(mesh => mesh.HasMeta("clothAnchor") && mesh.Mesh is not null))
        {
            for (var surface = 0; surface < mesh.Mesh!.GetSurfaceCount(); surface++)
            {
                var material = mesh.GetActiveMaterial(surface) as ShaderMaterial;
                rows.Add(new JsonObject
                {
                    ["nodePath"] = ViewText(mesh.GetPath().ToString()),
                    ["surface"] = ViewNumber(surface),
                    ["visibleInTree"] = ViewFlag(mesh.IsVisibleInTree()),
                    ["clothAnchor"] = ViewText(mesh.GetMeta("clothAnchor").AsString()),
                    ["metricRestUv"] = ViewFlag(GeneratedCharacterKitDressing.HasMetricClothUv(mesh)),
                    ["boundUvPigment"] = ViewText(material?.GetShaderParameter("bound_uv_pigment").ToString()),
                    ["localFloorTexture"] = ViewText(material?.GetShaderParameter("local_floor_texture").ToString()),
                    ["textureScale"] = ViewText(material?.GetShaderParameter("texture_scale").ToString()),
                    ["animation"] = ViewText(animation?.CurrentAnimation),
                    ["animationPosition"] = ViewNumber(animation?.CurrentAnimationPosition)
                });
            }
        }
        return rows;
    }

    private JsonArray RinatSkinMaterialReadback()
    {
        var rows = new JsonArray();
        foreach (var mesh in _main!.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Where(mesh => mesh.Name.ToString() is "Rinat_Body_LOD0" or "Rinat_Body_LOD1"))
        {
            if (mesh.Mesh is null) continue;
            for (var surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                var source = mesh.Mesh.SurfaceGetMaterial(surface);
                var active = mesh.GetActiveMaterial(surface);
                var skin = active as StandardMaterial3D;
                rows.Add(new JsonObject
                {
                    ["nodePath"] = ViewText(mesh.GetPath().ToString()),
                    ["surface"] = ViewNumber(surface),
                    ["visibleInTree"] = ViewFlag(mesh.IsVisibleInTree()),
                    ["sourceName"] = ViewText(source?.ResourceName),
                    ["activeType"] = ViewText(active?.GetClass()),
                    ["activeAlbedoTexture"] = ViewText(skin?.AlbedoTexture?.ResourcePath),
                    ["roughness"] = ViewNumber(skin?.Roughness),
                    ["normalScale"] = ViewNumber(skin?.NormalScale),
                    ["softSkinResponse"] = ViewText(active is not null && active.HasMeta("softSkinResponse")
                        ? active.GetMeta("softSkinResponse").AsString() : null)
                });
            }
        }
        return rows;
    }

    private JsonArray BabaiRugMaterialReadback()
    {
        var rows = new JsonArray();
        foreach (var mesh in _main!.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Where(mesh => mesh.Name.ToString().StartsWith("HouseInterior_Rug", StringComparison.Ordinal)
                && ViewOwnerZone(mesh) == "house_old_pc" && mesh.Mesh is not null))
        {
            var material = mesh.Mesh!.GetSurfaceCount() > 0 ? mesh.GetActiveMaterial(0) : null;
            var parameters = new JsonObject();
            if (material is ShaderMaterial shader)
            {
                foreach (var name in new[] { "base_color", "shadow_color", "has_albedo_texture", "texture_scale", "texture_strength", "authored_uv_texture",
                    "bound_uv_pigment", "local_wood_texture", "local_floor_texture", "low_quality" })
                {
                    var value = shader.GetShaderParameter(name);
                    parameters[name] = value.VariantType == Variant.Type.Nil ? null : ViewText(value.ToString());
                }
                var textureValue = shader.GetShaderParameter("albedo_texture");
                var texture = textureValue.VariantType == Variant.Type.Object ? textureValue.AsGodotObject() as Texture2D : null;
                parameters["albedoTexturePath"] = ViewText(texture?.ResourcePath);
                parameters["albedoTextureWidth"] = ViewNumber(texture?.GetWidth());
                parameters["albedoTextureHeight"] = ViewNumber(texture?.GetHeight());
            }
            rows.Add(new JsonObject
            {
                ["nodePath"] = ViewText(mesh.GetPath().ToString()),
                ["visible"] = ViewFlag(mesh.Visible), ["visibleInTree"] = ViewFlag(mesh.IsVisibleInTree()),
                ["worldAabb"] = ViewAabb(mesh.GlobalTransform * mesh.GetAabb()),
                ["activeMaterialType"] = ViewText(material?.GetClass()),
                ["materialOverride"] = ViewText(mesh.MaterialOverride?.GetClass()),
                ["shaderParameters"] = parameters
            });
        }
        return rows;
    }

    private JsonObject BuildH019RoofCensus(Camera3D camera)
    {
        const string H019RootName = "MainStreetEastNeighborFacade";
        var roots = _main?.FindChildren("*", nameof(Node3D), true, false)
            .OfType<Node3D>().Where(node => node.Name == H019RootName).ToArray() ?? Array.Empty<Node3D>();
        var root = roots.Length == 1 ? roots[0] : null;
        var targetRows = new JsonArray();
        foreach (var targetName in new[] { "DwellingFacade_Roof_LOD0", "DwellingFacade_RoofSnow_LOD0", "DwellingFacade_Front_BoardedGable_LOD0", "DwellingFacade_Street_Wall_LOD0" })
        {
            var matches = root?.FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>().Where(mesh => mesh.Name == targetName).ToArray()
                ?? Array.Empty<MeshInstance3D>();
            var instances = new JsonArray();
            foreach (var mesh in matches)
                instances.Add(H019RoofMeshMetadata(mesh));
            targetRows.Add(new JsonObject
            {
                ["expectedName"] = ViewText(targetName),
                ["matchCount"] = ViewNumber(matches.Length),
                ["instances"] = instances
            });
        }

        var rootPaths = new JsonArray();
        foreach (var node in roots) rootPaths.Add(ViewText(node.GetPath().ToString()));
        return new JsonObject
        {
            ["subject"] = ViewText("ADR-H019"),
            ["rootNodeName"] = ViewText(H019RootName),
            ["rootMatchCount"] = ViewNumber(roots.Length),
            ["rootPaths"] = rootPaths,
            ["rootVisible"] = ViewFlag(root?.Visible),
            ["rootVisibleInTree"] = ViewFlag(root?.IsVisibleInTree()),
            ["rootLocalTransform"] = root is null ? null : ViewTransform(root.Transform),
            ["rootGlobalTransform"] = root is null ? null : ViewTransform(root.GlobalTransform),
            ["cameraCullMask"] = ViewNumber(camera.CullMask),
            ["targetMeshes"] = targetRows,
            ["liveGeometryRays"] = root is not null && System.Environment.GetEnvironmentVariable("URMAN_PROTECTED_RUN") == "1"
                ? H019LiveGeometryRays(camera, root) : null
        };
    }

    // Read-only source-face candidates: alpha, shader deformation and GPU culling can differ.
    private JsonArray H019LiveGeometryRays(Camera3D camera, Node3D root)
    {
        var meshes = _main!.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Where(mesh => mesh.IsVisibleInTree() && mesh.Mesh is not null
                && (mesh.Layers & camera.CullMask) != 0).ToArray();
        var result = new JsonArray();
        foreach (var localTarget in new[] { new Vector3(0f, 4.1f, -1.7f), new Vector3(-2f, 3.6f, -1.7f), new Vector3(2f, 3.6f, -1.7f) })
        {
            var from = camera.GlobalPosition;
            var target = root.ToGlobal(localTarget);
            var direction = (target - from).Normalized();
            var length = from.DistanceTo(target);
            var hits = new List<(MeshInstance3D Mesh, Vector3 Point, float Distance)>();
            var candidates = 0;
            var triangles = 0;
            foreach (var mesh in meshes)
            {
                var transform = mesh.GlobalTransform;
                if (!(transform * mesh.Mesh!.GetAabb()).IntersectsSegment(from, target)) continue;
                candidates++;
                var faces = mesh.Mesh.GetFaces();
                var nearest = float.PositiveInfinity;
                var point = Vector3.Zero;
                for (var index = 0; index + 2 < faces.Length; index += 3)
                {
                    triangles++;
                    var hit = Geometry3D.RayIntersectsTriangle(from, direction,
                        transform * faces[index], transform * faces[index + 1], transform * faces[index + 2]);
                    if (hit.VariantType == Variant.Type.Nil) continue;
                    var at = hit.AsVector3();
                    var distance = from.DistanceTo(at);
                    if (distance > length + .01f || distance >= nearest) continue;
                    nearest = distance;
                    point = at;
                }
                if (float.IsFinite(nearest)) hits.Add((mesh, point, nearest));
            }
            var rows = new JsonArray();
            foreach (var hit in hits.OrderBy(hit => hit.Distance).Take(8))
                rows.Add(new JsonObject
                {
                    ["nodePath"] = ViewText(hit.Mesh.GetPath().ToString()),
                    ["distance"] = ViewNumber(hit.Distance),
                    ["point"] = ViewVector(hit.Point),
                    ["sourceMesh"] = ViewText(hit.Mesh.Mesh!.ResourcePath)
                });
            result.Add(new JsonObject
            {
                ["from"] = ViewVector(from), ["target"] = ViewVector(target),
                ["broadPhaseCandidates"] = ViewNumber(candidates), ["trianglesChecked"] = ViewNumber(triangles),
                ["nearestSourceFaceCandidates"] = rows
            });
        }
        return result;
    }

    private static JsonObject H019RoofMeshMetadata(MeshInstance3D mesh)
    {
        var sourceMesh = mesh.Mesh!;
        var sourceAabb = sourceMesh.GetAabb();
        var globalAabb = mesh.GlobalTransform * sourceAabb;
        using var importedLods = sourceMesh is ArrayMesh array ? ImporterMesh.FromMesh(array) : null;
        var surfaces = new JsonArray();
        for (var surface = 0; surface < sourceMesh.GetSurfaceCount(); surface++)
        {
            var baseMaterial = sourceMesh.SurfaceGetMaterial(surface);
            var overrideMaterial = mesh.GetSurfaceOverrideMaterial(surface);
            var activeMaterial = mesh.GetActiveMaterial(surface);
            var activeShaderCode = (activeMaterial as ShaderMaterial)?.Shader?.Code;
            var lodDistances = new JsonArray();
            if (importedLods is not null)
                for (var lod = 0; lod < importedLods.GetSurfaceLodCount(surface); lod++)
                    lodDistances.Add(ViewNumber(importedLods.GetSurfaceLodSize(surface, lod)));
            surfaces.Add(new JsonObject
            {
                ["index"] = ViewNumber(surface),
                ["generatedLodDistances"] = lodDistances,
                ["meshMaterialType"] = ViewText(baseMaterial?.GetClass().ToString()),
                ["meshMaterialCullMode"] = baseMaterial is BaseMaterial3D sourceMaterial
                    ? ViewText(sourceMaterial.CullMode.ToString()) : null,
                ["meshMaterialName"] = ViewText(baseMaterial?.ResourceName),
                ["meshMaterialPath"] = ViewText(baseMaterial?.ResourcePath),
                ["surfaceOverrideName"] = ViewText(overrideMaterial?.ResourceName),
                ["surfaceOverridePath"] = ViewText(overrideMaterial?.ResourcePath),
                ["activeMaterialType"] = ViewText(activeMaterial?.GetClass().ToString()),
                ["activeMaterialName"] = ViewText(activeMaterial?.ResourceName),
                ["activeMaterialPath"] = ViewText(activeMaterial?.ResourcePath),
                ["activeSourceCullingPreserved"] = activeMaterial is not null
                    && activeMaterial.HasMeta("sourceCullingPreserved"),
                ["activeShaderCullDisabled"] = activeShaderCode?.Contains("cull_disabled", StringComparison.Ordinal),
                ["activeShaderHasWindVertexWrites"] = activeShaderCode is not null
                    && (activeShaderCode.Contains("VERTEX.x +=", StringComparison.Ordinal)
                        || activeShaderCode.Contains("VERTEX.z +=", StringComparison.Ordinal)),
                ["activeShaderPath"] = activeMaterial is ShaderMaterial shaderMaterial
                    ? ViewText(shaderMaterial.Shader?.ResourcePath)
                    : null
            });
        }

        var sceneOwner = mesh.Owner as Node3D;
        var parent = mesh.GetParent() as Node3D;
        return new JsonObject
        {
            ["nodePath"] = ViewText(mesh.GetPath().ToString()),
            ["instanceVisible"] = ViewFlag(mesh.Visible),
            ["visibleInTree"] = ViewFlag(mesh.IsVisibleInTree()),
            ["renderLayers"] = ViewNumber(mesh.Layers),
            ["castShadow"] = ViewText(mesh.CastShadow.ToString()),
            ["lodBias"] = ViewNumber(mesh.LodBias),
            ["windSwayInstanceOverride"] = ViewText(mesh.GetInstanceShaderParameter("wind_sway").ToString()),
            ["visibilityRangeBegin"] = ViewNumber(mesh.VisibilityRangeBegin),
            ["visibilityRangeEnd"] = ViewNumber(mesh.VisibilityRangeEnd),
            ["meshResourceName"] = ViewText(sourceMesh.ResourceName),
            ["meshResourcePath"] = ViewText(sourceMesh.ResourcePath),
            ["meshLocalAabb"] = ViewAabb(sourceAabb),
            ["meshGlobalAabb"] = ViewAabb(globalAabb),
            ["nodeLocalTransform"] = ViewTransform(mesh.Transform),
            ["nodeGlobalTransform"] = ViewTransform(mesh.GlobalTransform),
            ["materialAssignmentOwnerPath"] = ViewText(mesh.GetPath().ToString()),
            ["sceneOwnerPath"] = ViewText(mesh.Owner?.GetPath().ToString()),
            ["sceneOwnerLocalTransform"] = sceneOwner is null ? null : ViewTransform(sceneOwner.Transform),
            ["sceneOwnerGlobalTransform"] = sceneOwner is null ? null : ViewTransform(sceneOwner.GlobalTransform),
            ["parentPath"] = ViewText(parent?.GetPath().ToString()),
            ["parentGlobalTransform"] = parent is null ? null : ViewTransform(parent.GlobalTransform),
            ["materialOverrideName"] = ViewText(mesh.MaterialOverride?.ResourceName),
            ["materialOverridePath"] = ViewText(mesh.MaterialOverride?.ResourcePath),
            ["surfaces"] = surfaces
        };
    }

    private static JsonObject ViewAabb(Aabb bounds) => new()
    {
        ["position"] = ViewVector(bounds.Position),
        ["size"] = ViewVector(bounds.Size),
        ["end"] = ViewVector(bounds.End)
    };

    private static JsonObject ViewTransform(Transform3D transform) => new()
    {
        ["origin"] = ViewVector(transform.Origin),
        ["basisX"] = ViewVector(transform.Basis.X),
        ["basisY"] = ViewVector(transform.Basis.Y),
        ["basisZ"] = ViewVector(transform.Basis.Z)
    };

    // Main.SwitchZone leaves exactly one WorldEnvironment resource in place, so the zone
    // placement decides which one rather than a guess from tree order.
    private WorldEnvironment? ViewFrameEnvironmentNode()
    {
        var world = _main?.ConnectedWorld;
        var exterior = world?.GetNodeOrNull<WorldEnvironment>("Act1CoreWorldGreybox/AgentBExteriorWorld/AgentBEnvironment");
        if (world?.ActiveZoneId is not { } zone
            || !Act1WorldLayout.TryGetPlacement(zone, out var placement)
            || !placement.Interior)
            return exterior;
        var zoneNode = world.GetChildren()
            .FirstOrDefault(child => child is Node3D && ViewMeta(child, "logicalZoneId") == zone);
        var indoor = zoneNode?.FindChildren("*", "WorldEnvironment", true, false)
            .OfType<WorldEnvironment>()
            .FirstOrDefault(candidate => candidate.Environment is not null);
        return indoor ?? exterior;
    }

    private string? WriteViewJson(string path, string json)
    {
        try
        {
            System.IO.File.WriteAllText(path, json);
            return null;
        }
        catch (System.Exception error)
        {
            return $"could not write '{path}': {error.Message}.";
        }
    }

    private static bool ViewFileNameSafe(string name) =>
        name.Length is > 0 and <= 48 && name.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool ViewVector(string text, out Vector3 vector)
    {
        vector = Vector3.Zero;
        var values = text.Split(',').Select(value =>
            float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                && float.IsFinite(parsed) ? parsed : float.NaN).ToArray();
        if (values.Length != 3 || values.Any(float.IsNaN)) return false;
        vector = new Vector3(values[0], values[1], values[2]);
        return true;
    }

    private static string? ViewMeta(Node? node, string key) =>
        node is not null && node.HasMeta(key) ? node.GetMeta(key).AsString() : null;

    // Optional manifest text: a row that is not an object, misses the key, or writes it as
    // null/empty all resolve to "no authored value", so 'profile' absence keeps the zone default.
    private static string? ViewJsonText(JsonElement row, string key) =>
        row.ValueKind == JsonValueKind.Object
        && row.TryGetProperty(key, out var value)
        && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrEmpty(value.GetString())
            ? value.GetString()
            : null;

    private sealed class RenderHistogramBucket
    {
        public int Instances;
        public long Cost;
        public long ShadowCost;
    }

    private sealed class RenderHistogramState
    {
        public readonly Dictionary<string, RenderHistogramBucket> ByPath = new();
        public readonly Dictionary<string, RenderHistogramBucket> ByName = new();
        public readonly RenderHistogramBucket Totals = new();
        public readonly RenderHistogramBucket SmallCasters = new();
    }

    // Diagnostic: which owners put the most surfaces into this view. Single pass over the
    // visible 3D tree, frustum + visibility-range culled by world AABB, grouped by a
    // collapsed node-path family. Failure is reported in-band and never breaks the capture.
    private JsonNode BuildRenderHistogram(Camera3D camera)
    {
        try
        {
            var root = GetTree().Root;
            var planes = new Plane[camera.GetFrustum().Count];
            for (var i = 0; i < planes.Length; i++)
                planes[i] = camera.GetFrustum()[i];
            var camPos = camera.GlobalPosition;
            var far = camera.Far;
            var state = new RenderHistogramState();
            RenderHistogramWalk(root, root, camPos, far, planes, state);
            return new JsonObject
            {
                ["groups"] = ViewNumber(state.ByPath.Count),
                ["top"] = RenderHistogramRows(state.ByPath, 30),
                ["topByName"] = RenderHistogramRows(state.ByName, 40),
                ["totals"] = new JsonObject
                {
                    ["instances"] = ViewNumber(state.Totals.Instances),
                    ["cost"] = ViewNumber(state.Totals.Cost),
                    ["shadowCost"] = ViewNumber(state.Totals.ShadowCost),
                    // Shadow casters whose world AABB (per instance for MultiMesh) is under 0.5 m.
                    ["castsShadowSmall"] = new JsonObject
                    {
                        ["instances"] = ViewNumber(state.SmallCasters.Instances),
                        ["cost"] = ViewNumber(state.SmallCasters.Cost),
                        ["shadowCost"] = ViewNumber(state.SmallCasters.ShadowCost)
                    }
                }
            };
        }
        catch (System.Exception exception)
        {
            return new JsonObject { ["error"] = ViewText(exception.Message) };
        }
    }

    private static JsonArray RenderHistogramRows(Dictionary<string, RenderHistogramBucket> groups, int take)
    {
        var rows = new JsonArray();
        foreach (var pair in groups.OrderByDescending(item => item.Value.Cost).Take(take))
            rows.Add(new JsonObject
            {
                ["owner"] = ViewText(pair.Key),
                ["instances"] = ViewNumber(pair.Value.Instances),
                ["cost"] = ViewNumber(pair.Value.Cost),
                ["shadowCost"] = ViewNumber(pair.Value.ShadowCost)
            });
        return rows;
    }

    private static void RenderHistogramAdd(Dictionary<string, RenderHistogramBucket> groups, string key,
        long instances, long cost, long shadow)
    {
        if (!groups.TryGetValue(key, out var bucket))
            groups[key] = bucket = new RenderHistogramBucket();
        bucket.Instances += (int)instances;
        bucket.Cost += cost;
        bucket.ShadowCost += shadow;
    }

    private static void RenderHistogramWalk(Node node, Node root, Vector3 camPos, float far, Plane[] planes,
        RenderHistogramState state)
    {
        // A hidden Node3D hides its whole subtree, so this equals IsVisibleInTree() for descendants.
        if (node is Node3D node3D && !node3D.Visible)
            return;
        if (node is SubViewport)
            return;
        if (node is GeometryInstance3D geometry)
        {
            int surfaces;
            long instances = 1;
            Aabb local;
            Aabb unit = default;
            if (geometry is MeshInstance3D meshInstance)
            {
                surfaces = meshInstance.Mesh?.GetSurfaceCount() ?? 0;
                local = meshInstance.GetAabb();
                unit = local;
            }
            else if (geometry is MultiMeshInstance3D multiInstance && multiInstance.Multimesh is { } multi)
            {
                surfaces = multi.Mesh?.GetSurfaceCount() ?? 0;
                instances = multi.VisibleInstanceCount < 0 ? multi.InstanceCount : multi.VisibleInstanceCount;
                local = multiInstance.GetAabb();
                unit = multi.Mesh?.GetAabb() ?? default;
            }
            else
            {
                surfaces = 0;
                local = default;
            }
            if (surfaces > 0 && instances > 0)
            {
                var world = geometry.GlobalTransform * local;
                var visible = true;
                foreach (var plane in planes)
                {
                    // Outward-facing frustum planes: reject when even the AABB corner furthest
                    // along the normal is still outside.
                    var corner = new Vector3(
                        plane.Normal.X >= 0f ? world.End.X : world.Position.X,
                        plane.Normal.Y >= 0f ? world.End.Y : world.Position.Y,
                        plane.Normal.Z >= 0f ? world.End.Z : world.Position.Z);
                    if (plane.DistanceTo(corner) > 0f)
                    {
                        visible = false;
                        break;
                    }
                }
                if (visible)
                {
                    var distance = camPos.DistanceTo(world.GetCenter());
                    if (distance > far
                        || (geometry.VisibilityRangeEnd > 0f && distance > geometry.VisibilityRangeEnd)
                        || (geometry.VisibilityRangeBegin > 0f && distance < geometry.VisibilityRangeBegin))
                        visible = false;
                }
                if (visible)
                {
                    var cost = surfaces * instances;
                    var shadow = geometry.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off ? cost : 0;
                    RenderHistogramAdd(state.ByPath, RenderHistogramOwnerKey(root.GetPathTo(node).ToString()),
                        instances, cost, shadow);
                    RenderHistogramAdd(state.ByName, RenderHistogramNameKey(node.Name.ToString()),
                        instances, cost, shadow);
                    state.Totals.Instances += (int)instances;
                    state.Totals.Cost += cost;
                    state.Totals.ShadowCost += shadow;
                    if (shadow > 0)
                    {
                        var size = (geometry.GlobalTransform * unit).Size;
                        if (System.Math.Max(size.X, System.Math.Max(size.Y, size.Z)) < 0.5f)
                        {
                            state.SmallCasters.Instances += (int)instances;
                            state.SmallCasters.Cost += cost;
                            state.SmallCasters.ShadowCost += shadow;
                        }
                    }
                }
            }
        }
        var count = node.GetChildCount();
        for (var i = 0; i < count; i++)
            RenderHistogramWalk(node.GetChild(i), root, camPos, far, planes, state);
    }

    private static string RenderHistogramNameKey(string name)
    {
        // "@Node3D@314" -> "@Node3D"; other names lose a trailing _LODn, any "@..." tail and all digits.
        var original = name;
        var lod = name.LastIndexOf("_LOD", System.StringComparison.Ordinal);
        if (lod > 0 && name.AsSpan(lod + 4).IndexOfAnyExceptInRange('0', '9') < 0)
            name = name.Substring(0, lod);
        var at = name.IndexOf('@', 1 < name.Length ? 1 : 0);
        if (at > 0)
            name = name.Substring(0, at);
        var cleaned = new string(name.Where(c => c is < '0' or > '9').ToArray()).TrimEnd('@');
        return cleaned.Length > 0 ? cleaned : original;
    }

    private static string RenderHistogramOwnerKey(string path)
    {
        var segments = path.Split('/');
        var take = System.Math.Min(9, segments.Length);
        var parts = new string[take];
        for (var i = 0; i < take; i++)
        {
            var trimmed = segments[i].TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd('@');
            parts[i] = trimmed.Length > 0 ? trimmed : segments[i];
        }
        return string.Join('/', parts);
    }

    private static JsonNode? ViewText(string? value) =>
        string.IsNullOrEmpty(value) ? null : JsonValue.Create(value);

    private static JsonNode? ViewFlag(bool? value) =>
        value is null ? null : JsonValue.Create(value.Value);

    private static JsonNode? ViewNumber(double? value) =>
        value is { } number && double.IsFinite(number)
            ? JsonNode.Parse(number.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))
            : null;

    private static JsonNode? ViewProbe(System.Func<string> read)
    {
        try
        {
            return ViewText(read());
        }
        catch (System.Exception)
        {
            return null;
        }
    }

    private static JsonObject ViewVector(Vector3 value) => new()
    {
        ["x"] = ViewNumber(value.X),
        ["y"] = ViewNumber(value.Y),
        ["z"] = ViewNumber(value.Z)
    };

    private static async void QuitAfterViewCaptureAsync(SceneTree tree)
    {
        // Let the capture state machine release its scene references before
        // collecting C# resource wrappers and flushing deferred render frees.
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        System.GC.Collect();
        System.GC.WaitForPendingFinalizers();
        for (var frame = 0; frame < 3; frame++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Node.PrintOrphanNodes();
        GD.Print("view-capture: scene/resource cleanup completed");
        tree.Quit();
    }
}
