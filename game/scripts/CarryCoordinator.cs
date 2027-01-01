using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Urman.Core.World;

namespace Urman.Godot;

/// <summary>
/// One input owner (FirstPersonController), one item owner (runtime custody).
/// The coordinator validates the physical attempt, commits it, then projects the
/// snapshot. Rejected attempts never move a prop or change a tool's result.
/// </summary>
public partial class CarryCoordinator : Node
{
    private const float Reach = 2.7f;
    private const float SlopeLimit = .90f;
    private readonly List<CarryableProp> _props = new();
    private readonly List<YardTool> _tools = new();
    private RuntimeBridge? _bridge;
    private FirstPersonController? _player;
    private Camera3D? _camera;
    private object? _registeredSession;
    private bool _registering;
    private bool _busy;
    private JsonElement? _lastProjection;
    private CarryableProp? _held;
    private string _feedback = string.Empty;
    private ulong _feedbackUntil;
    private string _zoneId = "village_day";
    private bool _exterior = true;
    private string? _heldPoseItem;
    private bool _heldPoseValid;
    private Vector3 _heldOwnerFeetAtPose;
    private (string ItemId, Vector3 Position)? _approvedHeldPose;
    private int _heldPlayerTransformRevision = -1;
    private ulong _lastInputPhysicsFrame;
    private ulong _movementObstructedUntil;
    private int _interactionPresses;
    private string? _placementPreviewItem;
    private float _placementPreviewYaw;
    private int _placementPreviewTransformRevision = -1;
    private ulong _placementPreviewUntil;
    private bool _placementPreviewValid;
    private string _placementPreviewReason = string.Empty;
    // The formatted placement hint for the current preview generation. The prompt
    // is rebuilt every frame while the player looks at a target, and both branches
    // interpolate the validity and reason; those only change when TryPlacement runs
    // again, so the text is built at the same moment and reused until then.
    private string? _placementPreviewHint;

    internal CarryableProp? HeldItem => _held;
    internal StaticBody3D? BoxShelf { get; set; }
    private bool IsShelfBox(CarryableProp? prop) => BoxShelf is not null
        && prop is { Kind: CarryableProp.ItemKind.Crate, Class: CarryableProp.ItemClass.Light };
    internal IReadOnlyList<CarryableProp> Items => _props;
    internal bool ActionInProgress => _busy || _registering;
    internal bool IsRegisteredForSession(object session)
    {
        if (_registering || !ReferenceEquals(_registeredSession, session)
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || !ReferenceEquals(session, bridge.SessionIdentity))
            return false;
        if (_props.Count == 0) return true;

        var state = bridge.SelectRuntimeState();
        if (!state.TryGetProperty(CustodyStore.DefaultStateKey, out var custody)
            || custody.ValueKind != JsonValueKind.Array)
            return false;
        var registeredIds = custody.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("itemId", out var id) && id.ValueKind == JsonValueKind.String)
            .Select(item => item.GetProperty("itemId").GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        return _props.All(prop => registeredIds.Contains(prop.ItemId));
    }
    internal Task<bool> PendingAction { get; private set; } = Task.FromResult(true);
    internal int InteractionPresses => _interactionPresses;
    internal bool HasValidHeldPose => _held is null || (_heldPoseValid && _heldPoseItem == _held.ItemId
        && _player is not null && _heldPlayerTransformRevision == _player.PresentationTransformRevision);
    public IReadOnlyList<string> ItemIds => _props.Select(prop => prop.ItemId).ToArray();

    public static CarryCoordinator Create(IEnumerable<CarryableProp> props)
    {
        var owner = new CarryCoordinator { Name = "CarryCoordinator" };
        foreach (var prop in props) owner.Register(prop);
        return owner;
    }

    public void Register(CarryableProp prop)
    {
        if (_props.Any(item => item.ItemId == prop.ItemId))
            throw new InvalidOperationException($"Duplicate carry item {prop.ItemId}.");
        _props.Add(prop);
        AddChild(prop);
    }

    public void Register(YardTool tool)
    {
        if (_props.Any(item => item.ItemId == tool.Prop.ItemId))
            throw new InvalidOperationException($"Duplicate tool {tool.ToolId}.");
        _tools.Add(tool);
        _props.Add(tool.Prop);
        AddChild(tool);
    }

    public override void _Ready() => AddToGroup("carry_coordinator");

    public void AttachRuntimeState(RuntimeBridge bridge)
    {
        _bridge = bridge;
        ApplyWorldState();
    }

    // Called only by the ordinary controller, after modal gating and movement.
    // true consumes this frame's world interaction; false leaves a narrative
    // target to the controller, including when a lamp is held in the other hand.
    internal bool HandlePlayerInput(FirstPersonController player, Camera3D camera, out string prompt)
    {
        _player = player;
        _camera = camera;
        _lastInputPhysicsFrame = Engine.GetPhysicsFrames();
        prompt = string.Empty;
        if (player.ModalOpen || _bridge?.SessionIdentity is not { } session) return false;
        if (!ReferenceEquals(_registeredSession, session)) ApplyWorldState();
        if (_registering || !ReferenceEquals(_registeredSession, session)) return false;

        using var hit = Trace(camera.GlobalPosition, camera.GlobalPosition - camera.GlobalBasis.Z * Reach, 7u);
        var target = hit.Count == 0 ? null : hit["collider"].AsGodotObject();
        if (_held is null && BoxShelf is not null
            && target is not (InteractionTarget or CarryableProp or YardUseTarget or YardMechanism))
        {
            var distance = hit.Count == 0 ? Reach : camera.GlobalPosition.DistanceTo(hit["position"].AsVector3());
            target = VisibleBoxNearAim(camera.GlobalPosition, -camera.GlobalBasis.Z, distance) ?? target;
        }
        if (_held is not null) UpdateHeld();
        if (_busy)
        {
            prompt = "…";
            return true;
        }

        var interact = Input.IsActionJustPressed("interact");
        if (interact) _interactionPresses++;
        if (_held is { Kind: CarryableProp.ItemKind.Lantern } lamp && Input.IsActionJustPressed("carry_use"))
        {
            prompt = $"{Hint("carry_use")} Переключить фонарь";
            PendingAction = LightAsync(lamp, !lamp.LightOn);
            return true;
        }
        if (_held is { Kind: not CarryableProp.ItemKind.Lantern }
            && Input.IsActionJustPressed("carry_use"))
        {
            prompt = $"{Hint("carry_use")} безопасно опустить рядом";
            PendingAction = RecoverPlacementAsync();
            return true;
        }
        if (!Input.IsActionJustPressed("carry_place") && !Input.IsActionJustPressed("carry_rotate")
            && HandleMechanism(target, interact, out prompt))
        {
            if (_held is { Kind: CarryableProp.ItemKind.Lantern }) prompt += $" · {Hint("carry_use")} фонарь";
            if (_held is not null) prompt += "\n" + PlacementHint();
            if (_held is { Kind: not CarryableProp.ItemKind.Lantern }) prompt += RecoveryPlacementHint();
            return true;
        }
        if (_held is not null)
        {
            var shelfBox = IsShelfBox(_held);
            // A commit may finish synchronously and clear _held. Finish this
            // input branch before consulting it again, and never replace the
            // accepted action's task with a second same-frame rejection.
            if (Input.IsActionJustPressed("carry_place"))
            {
                prompt = shelfBox ? PlacementHint() : "Поставить предмет";
                PendingAction = PlaceAsync();
                if (shelfBox && Time.GetTicksMsec() < _feedbackUntil) prompt = _feedback;
                return true;
            }
            if (Input.IsActionJustPressed("carry_rotate"))
            {
                prompt = "Повернуть предмет";
                PendingAction = RotateAsync();
                return true;
            }
            if (target is YardUseTarget use && !use.Completed)
            {
                var correct = _held.ToolId == use.Tool.ToolId;
                prompt = correct ? $"{player.InteractionHint} {use.Prompt}"
                    : $"Здесь пригодится {use.Tool.ToolName.ToLowerInvariant()}";
                if (interact)
                {
                    if (correct) PendingAction = UseAsync(use);
                    else Feedback($"{_held.PromptName}: здесь не поможет. Нужна {use.Tool.ToolName.ToLowerInvariant()}.");
                }
                prompt += " · " + PlacementHint() + RecoveryPlacementHint();
            }
            else if (target is InteractionTarget && _held.Class != CarryableProp.ItemClass.Bulky)
            {
                // The held lamp does not swallow a conversation or document.
                return false;
            }
            else
            {
                prompt = shelfBox ? PlacementHint()
                    : $"{PlacementHint()} · {Hint("carry_rotate")} повернуть" + RecoveryPlacementHint();
                if (_held.Kind == CarryableProp.ItemKind.Lantern)
                {
                    prompt = $"{Hint("carry_use")} {(_held.LightOn ? "выключить" : "включить")} фонарь · " + prompt;
                    if (interact) PendingAction = LightAsync(_held, !_held.LightOn);
                }
                else if (interact) PendingAction = PlaceAsync();
            }
            if (Time.GetTicksMsec() < _feedbackUntil) prompt = _feedback;
            else if (Time.GetTicksMsec() < _movementObstructedUntil)
                prompt = shelfBox ? "Шкатулка задевает край. Отступите на шаг."
                    : "Предмет упирается в преграду. Отойдите назад или в сторону.\n" + prompt;
            return true;
        }

        if (target is CarryableProp prop && CanPickUp(prop))
        {
            prompt = IsShelfBox(prop) ? $"{player.InteractionHint} Взять шкатулку"
                : $"{player.InteractionHint} Взять: {prop.PromptName}";
            if (interact) PendingAction = TakeAsync(prop);
            if (Time.GetTicksMsec() < _feedbackUntil) prompt = _feedback;
            return true;
        }
        if (target is YardUseTarget needed && !needed.Completed
            && (needed.UseId != "woodpile" || !_bridge.IsPhotoWorldsCampaign))
        {
            prompt = $"{needed.Prompt} — нужна {needed.Tool.ToolName.ToLowerInvariant()}";
            if (interact) Feedback($"Возьмите {needed.Tool.ToolName.ToLowerInvariant()} и поднесите к этому месту.");
            if (Time.GetTicksMsec() < _feedbackUntil) prompt = _feedback;
            return true;
        }
        return false;
    }

    private string Hint(string action) => InputBindingService.ActionHint(action, _player?.CurrentInputDevice == "gamepad");

    // Called only when the controller found no usable action or authored hint
    // after looking past a repeat target. Keep the same placement preview.
    internal string HeldPlacementFallback()
    {
        if (_held is null || ActionInProgress || _bridge?.SessionIdentity is not { } session
            || !ReferenceEquals(_registeredSession, session)) return string.Empty;
        return Time.GetTicksMsec() < _feedbackUntil ? _feedback : PlacementHint() + RecoveryPlacementHint();
    }

    // Only the controller reports an actual attempted input. Read-only sweep
    // diagnostics do not produce feedback or mutate this presentation state.
    internal void ObserveCarriedMovement(Vector3 requested, Vector3 applied)
    {
        var attempted = new Vector2(requested.X, requested.Z).LengthSquared() > .001f;
        if (_held is not null && attempted && new Vector2(applied.X, applied.Z).LengthSquared() <= .001f)
            _movementObstructedUntil = Time.GetTicksMsec() + 1200;
        else if (_held is null || attempted) _movementObstructedUntil = 0;
    }

    private string PlacementHint()
    {
        if (_held is null || _player is null) return string.Empty;
        var now = Time.GetTicksMsec();
        // Preview the same support/clearance rule as the eventual attempt. One
        // short-lived result bounds physics queries while the camera moves;
        // placing always rechecks the current world and never trusts this cache.
        if (_placementPreviewItem != _held.ItemId || _placementPreviewYaw != _held.YawDegrees
            || _placementPreviewTransformRevision != _player.PresentationTransformRevision
            || now >= _placementPreviewUntil)
        {
            _placementPreviewValid = TryPlacement(_held, out _, out _placementPreviewReason, out var onShelf);
            _placementPreviewItem = _held.ItemId;
            _placementPreviewYaw = _held.YawDegrees;
            _placementPreviewTransformRevision = _player.PresentationTransformRevision;
            _placementPreviewUntil = now + 100;
            _placementPreviewHint = null;
            if (IsShelfBox(_held))
                _placementPreviewHint = !_placementPreviewValid ? string.Empty
                    : onShelf ? $"{Hint("carry_place")} Поставить на полку" : $"{Hint("carry_place")} Поставить здесь";
        }
        return _placementPreviewHint ??= _placementPreviewValid
            ? $"{Hint("carry_place")} поставить здесь"
            : $"{Hint("carry_place")} нельзя поставить: {_placementPreviewReason}";
    }

    private string RecoveryPlacementHint() => _held is { Kind: not CarryableProp.ItemKind.Lantern }
        && !IsShelfBox(_held) && !_placementPreviewValid
        ? $" · {Hint("carry_use")} безопасно опустить рядом" : string.Empty;

    private global::Godot.Collections.Dictionary Trace(Vector3 from, Vector3 to, uint mask = 3u)
    {
        using var ray = PhysicsRayQueryParameters3D.Create(from, to, mask);
        // The caller owns the returned dictionary; only the per-call exclusion array
        // has to be released here (the parameters object holds its own reference).
        var traceExclude = _player is not null
            ? new global::Godot.Collections.Array<Rid> { _player.GetRid() } : null;
        using var traceExcludeOwner = (global::Godot.Collections.Array?)traceExclude;
        if (traceExclude is not null) ray.Exclude = traceExclude;
        return _camera!.GetWorld3D().DirectSpaceState.IntersectRay(ray);
    }

    // Local checks use the exact production ray. This does not mutate state,
    // create a second picker, or expose debug controls in an ordinary game.
    internal string DescribeAim()
    {
        if (_camera is null) return "carry camera not attached";
        using var hit = Trace(_camera.GlobalPosition, _camera.GlobalPosition - _camera.GlobalBasis.Z * Reach, 7u);
        var collider = hit.Count == 0 ? null : hit["collider"].AsGodotObject() as Node;
        var point = hit.Count == 0 ? Vector3.Zero : hit["position"].AsVector3();
        var shape = collider is CollisionObject3D body
            ? body.ShapeOwnerGetOwner(body.ShapeFindOwner(hit["shape"].AsInt32())) as Node : null;
        var prop = collider as CarryableProp;
        var pause = GetTree().GetFirstNodeInGroup("pause_menu") as PauseMenuUi;
        return $"camera={_camera.GlobalPosition} ray={-_camera.GlobalBasis.Z} hit={collider?.GetPath()} shape={shape?.GetPath()} at={point} "
            + $"held={_held?.ItemId} busy={_busy} registering={_registering} registered={ReferenceEquals(_registeredSession, _bridge?.SessionIdentity)} "
            + $"heldPosition={_held?.GlobalPosition} heldPoseValid={_heldPoseValid} light={_held?.LightOn} "
            + $"targetState={prop?.State} targetVisible={prop?.IsVisibleInTree()} targetConcealed={prop?.IsConcealed} "
            + $"modal={_player?.ModalOpen} pause={pause?.IsOpen} focused={DisplayServer.WindowIsFocused()} "
            + $"physicsEnabled={_player?.IsPhysicsProcessing()} treePaused={GetTree().Paused} "
            + $"inputFrame={_lastInputPhysicsFrame}/{Engine.GetPhysicsFrames()} interactPresses={_interactionPresses} "
            + $"feedback={_feedback} pickupProbe={LastPickupProbe}";
    }

    private void UpdateHeld()
    {
        if (_held is null || _camera is null || _player is null) return;
        // Doorway/load relocation carries the same object with its owner. Only
        // continuous walking sweeps from the previous frame's held position.
        if (_heldPlayerTransformRevision != _player.PresentationTransformRevision)
        {
            _heldPoseValid = false;
            _movementObstructedUntil = 0;
            _heldPlayerTransformRevision = _player.PresentationTransformRevision;
        }
        if (_heldPoseItem != _held.ItemId) _heldPoseValid = false;
        _heldPoseItem = _held.ItemId;
        if (TryHeldPose(_held, Vector3.Zero, _held.YawDegrees, out var pose))
        {
            _held.HoldAt(SeatGripAgainstBody(_held, pose));
            _heldOwnerFeetAtPose = _player.GlobalPosition;
            _heldPoseValid = true;
        }
    }

    // VIS-047: one everyday action, one thing — the firewood log from the woodpile.
    // The accepted physics pose says where the item is allowed to be; this says where
    // it reads as *held by the body*. The item slides back along the line of sight
    // until its own surface touches the front of the winter coat, and stops there.
    // Nothing is pushed through the body, the camera or a door, and no interaction
    // identity, custody record or placement rule is touched: the same node the
    // accepted pose already owns simply gets its visual hold point.
    private const float GripCameraClearance = .22f;
    private const float MaxGripSeatMetres = .55f;
    private static readonly float[] GripSeatSteps = [1f, .5f, .25f, 0f];
    private float _gripSeatMetres;
    private string _gripSeatItem = string.Empty;

    private Vector3 SeatGripAgainstBody(CarryableProp prop, Vector3 pose)
    {
        // A small box rests in the extended hand. Pulling it to the coat
        // moves its entire lid below the view while aiming at the shelf.
        if (_player is null || _camera is null || IsShelfBox(prop)) return pose;
        var forward = -_camera.GlobalBasis.Z;
        var facing = new Vector3(forward.X, 0f, forward.Z);
        if (facing.LengthSquared() < .000001f || !_player.TryGetCarryGrip(facing, out var grip))
        {
            ReportGrip(prop, 0f, 0f, "no-body-envelope");
            return pose;
        }

        facing = facing.Normalized();
        if (_gripSeatItem != prop.ItemId)
        {
            _gripSeatItem = prop.ItemId;
            _gripSeatMetres = 0f;
        }

        // The prop's own footprint along the sight line, from its authored yaw: a
        // board held lengthways has to come much closer than a crate held square.
        var basis = Basis.FromEuler(new(0, Mathf.DegToRad(prop.YawDegrees), 0));
        var extent = prop.Size.X * .5f * Math.Abs(basis.X.Dot(facing))
            + prop.Size.Z * .5f * Math.Abs(basis.Z.Dot(facing));
        var gap = (pose - grip.CoatFront).Dot(facing) - extent;
        if (gap <= AccessibilityPresentation.CarryGripContactTolerance)
        {
            _gripSeatMetres = 0f;
            ReportGrip(prop, gap, gap, "already-touching");
            return pose;
        }

        var wanted = Mathf.Min(gap - AccessibilityPresentation.CarryGripContactTolerance, MaxGripSeatMetres);
        // Ordinary walking bobs the eye, so the grip settles over a few frames; the
        // reduced-motion camera is already steady and the seat is placed at once and
        // then held, instead of creeping toward the coat every tick.
        var settle = AccessibilityPresentation.CarryGripSettleSeconds(_player.ReducedMotion);
        var seat = settle <= 0f
            ? wanted
            : Mathf.MoveToward(_gripSeatMetres, wanted, wanted / settle * (float)GetProcessDeltaTime());
        // A doorway in front of the chest is a real blocker: back the seat off in
        // bounded steps rather than burying the log in it, and never below contact.
        foreach (var fraction in GripSeatSteps)
        {
            var candidate = seat * fraction;
            var seated = pose - facing * candidate;
            var centre = seated + Vector3.Up * prop.Height * .5f;
            if (_camera.GlobalPosition.DistanceTo(centre) - extent < GripCameraClearance) continue;
            if (candidate > 0f && !ClearVolume(prop, seated, prop.YawDegrees)) continue;
            _gripSeatMetres = candidate;
            ReportGrip(prop, gap, gap - candidate, candidate <= 0f ? "refused-blocked" : "seated");
            return seated;
        }

        _gripSeatMetres = 0f;
        ReportGrip(prop, gap, gap, "no-clear-seat");
        return pose;
    }

    /// <summary>
    /// VIS-047: the card's acceptance is a measurement, so the numbers travel with the
    /// item and a capture or a receipt can read them without a second code path.
    /// </summary>
    private void ReportGrip(CarryableProp prop, float gap, float seatedGap, string status)
    {
        prop.SetMeta("carryGripGapMetres", gap);
        prop.SetMeta("carryGripSeatedGapMetres", Math.Max(0f, seatedGap));
        prop.SetMeta("carryGripSeatMetres", _gripSeatMetres);
        prop.SetMeta("carryGripContactToleranceMetres", AccessibilityPresentation.CarryGripContactTolerance);
        prop.SetMeta("carryGripReducedMotion", _player?.ReducedMotion == true);
        prop.SetMeta("carryGripStatus", status);
    }

    // Keep unused props in custody and on their supports. A saved held or
    // placed item retains its ordinary controls, even back at its original spot.
    private bool CanPickUp(CarryableProp prop) =>
        !prop.IsConcealed && prop.IsVisibleInTree()
        && prop.State is (CarryableProp.CarryState.World or CarryableProp.CarryState.Placed or CarryableProp.CarryState.Combined)
        && (prop.ItemId is not ("carry-cloth" or "carry-bucket" or "carry-axe") || prop.HasOwnDeviation
            || _bridge?.IsPhotoWorldsCampaign != true);

    private Task<bool> TakeAsync(CarryableProp prop) => CommitAsync(async () =>
    {
        if (_held is not null || !CanPickUp(prop)) return false;
        if (IsSupportingSomething(prop))
        {
            Feedback("Сначала сойдите с опоры и снимите с неё вещи.");
            return false;
        }
        if (!TryHeldPose(prop, Vector3.Zero, prop.YawDegrees, out var heldPose, fromWorld: true))
        {
            Feedback("Предмет задевает преграду. Подойдите с открытой стороны.");
            return false;
        }
        var heldRecord = Placement(prop, "held", yaw: prop.YawDegrees);
        heldRecord["assembly"] = string.Empty;
        var changes = new JsonArray { heldRecord };
        if (!string.IsNullOrEmpty(prop.AssemblyKey))
            changes.Add(new JsonObject { ["propId"] = prop.AssemblyKey, ["solved"] = false });
        _approvedHeldPose = (prop.ItemId, heldPose);
        return await _bridge!.DispatchWorldCustodyAsync(Transfer(prop, "world", "player"), changes);
    }, clearFeedbackOnSuccess: true);

    private Task<bool> PlaceAsync() => CommitAsync(async () =>
    {
        if (_held is null) return false;
        if (!TryPlacement(_held, out var point, out var reason))
        {
            Feedback(reason);
            return false;
        }
        var record = Placement(_held, "placed", point, _held.YawDegrees);
        record["zone"] = _exterior ? string.Empty : _zoneId;
        return await _bridge!.DispatchWorldCustodyAsync(Transfer(_held, "player", "world"), new JsonArray { record });
    }, clearFeedbackOnSuccess: true);

    private Task<bool> RecoverPlacementAsync() => CommitAsync(async () =>
    {
        if (_held is null)
        {
            Feedback("Сначала возьмите предмет.");
            return false;
        }
        if (!TrySafeSetDown(_held, out var point, out var reason))
        {
            Feedback(reason);
            return false;
        }
        var record = Placement(_held, "placed", point, _held.YawDegrees);
        record["zone"] = _exterior ? string.Empty : _zoneId;
        return await _bridge!.DispatchWorldCustodyAsync(Transfer(_held, "player", "world"), new JsonArray { record });
    }, clearFeedbackOnSuccess: true);

    private Task<bool> RotateAsync() => CommitAsync(() =>
    {
        if (_held is null) return Task.FromResult(false);
        var yaw = Mathf.PosMod(_held.YawDegrees + 15f, 360f);
        if (!CanRotateHeld(_held, yaw))
        {
            Feedback("Повернуть мешает преграда. Отойдите немного.");
            return Task.FromResult(false);
        }
        return _bridge!.DispatchWorldPropsAsync(new JsonArray { Placement(_held, "held", yaw: yaw) });
    });

    private Task<bool> LightAsync(CarryableProp prop, bool enabled) => CommitAsync(() =>
        _bridge!.DispatchWorldPropsAsync(new JsonArray { new JsonObject { ["propId"] = prop.ItemId, ["light"] = enabled } }));

    private Task<bool> UseAsync(YardUseTarget use) => CommitAsync(() =>
    {
        if (_held?.ToolId != use.Tool.ToolId || use.Completed) return Task.FromResult(false);
        return _bridge!.DispatchWorldPropsAsync(new JsonArray
        { new JsonObject { ["propId"] = use.StateKey, ["visible"] = !use.InitialVisible } });
    });

    private async Task<bool> CommitAsync(Func<Task<bool>> command, bool clearFeedbackOnSuccess = false)
    {
        if (_busy || _registering || _player?.ModalOpen != false || _bridge?.SessionIdentity is not { } session
            || !ReferenceEquals(session, _registeredSession)) return false;
        _busy = true;
        try
        {
            var committed = await command();
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || !ReferenceEquals(session, _bridge.SessionIdentity)) return false;
            if (committed)
            {
                ApplyWorldState();
                // Successful pickup/placement supersedes the preceding refusal.
                // Other actions keep their fresh mechanism results.
                if (clearFeedbackOnSuccess) { _feedback = string.Empty; _feedbackUntil = 0; }
            }
            else if (Time.GetTicksMsec() >= _feedbackUntil) Feedback("Не получилось. Предмет остался на месте.");
            return committed;
        }
        catch (Exception error)
        {
            GD.PushWarning($"carry: transaction rejected: {error.Message}");
            Feedback("Действие не сохранилось. Можно попробовать ещё раз.");
            return false;
        }
        finally { _approvedHeldPose = null; _busy = false; }
    }

    internal bool TryPlacement(CarryableProp prop, out Vector3 point, out string reason) =>
        TryPlacement(prop, out point, out reason, out _);

    private bool TryPlacement(CarryableProp prop, out Vector3 point, out string reason, out bool onShelf)
    {
        onShelf = false;
        point = Vector3.Zero;
        reason = "Нужна ровная свободная опора";
        if (_camera is null || _player is null) return false;
        if (_held != prop || !HasValidHeldPose)
        { reason = "Сначала удержите предмет перед собой"; return false; }
        var origin = _camera.GlobalPosition;
        var forward = -_camera.GlobalBasis.Z;
        var horizontal = new Vector3(forward.X, 0, forward.Z).Normalized();
        var probe = origin + horizontal * Math.Max(1.15f, prop.HoldDistance);
        using var aimed = Trace(origin, origin + forward * Reach);
        if (aimed.Count > 0 && aimed["normal"].AsVector3().Y >= SlopeLimit
            && (aimed["position"].AsVector3() - _player.GlobalPosition).Length() > .7f)
        {
            onShelf = IsShelfBox(prop) && aimed["collider"].AsGodotObject() == BoxShelf;
            probe = onShelf ? BoxShelf!.GlobalPosition : aimed["position"].AsVector3() + Vector3.Up * .5f;
        }
        else if (IsShelfBox(prop)) { reason = "Наведитесь на ровную поверхность"; return false; }
        point = new(probe.X, probe.Y, probe.Z);
        var basis = Basis.FromEuler(new(0, Mathf.DegToRad(prop.YawDegrees), 0));
        var minY = float.PositiveInfinity;
        var maxY = float.NegativeInfinity;
        // A plank rests on both ends; requiring ground under its middle would
        // make a real short bridge impossible. Other items need the centre too.
        var feet = new List<Vector3>();
        if (prop.Kind != CarryableProp.ItemKind.Board) feet.Add(Vector3.Zero);
        foreach (var x in new[] { -.43f, .43f })
        foreach (var z in new[] { -.44f, .44f })
            feet.Add(new(prop.Size.X * x, 0, prop.Size.Z * z));
        foreach (var offset in feet)
        {
            var foot = point + basis * offset;
            using var support = Trace(new(foot.X, origin.Y + .3f, foot.Z), new(foot.X, origin.Y - 3f, foot.Z));
            if (support.Count == 0 || support["normal"].AsVector3().Y < SlopeLimit) return false;
            if (onShelf && support["collider"].AsGodotObject() != BoxShelf)
            { reason = "На полке не хватает места"; return false; }
            var y = support["position"].AsVector3().Y;
            minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
        }
        if (maxY - minY > .055f) { reason = "Край предмета останется без опоры"; return false; }
        point.Y = maxY + .006f;
        if (origin.DistanceTo(point) > Reach + .15f) { reason = "Слишком далеко"; return false; }
        using var visibility = Trace(origin, point + Vector3.Up * .035f);
        if (visibility.Count > 0 && visibility["position"].AsVector3().DistanceTo(point) > .10f)
        { reason = "Мешает преграда"; return false; }
        using var placementShape = new BoxShape3D { Size = prop.Size - new Vector3(.012f, .012f, .012f) };
        using var query = new PhysicsShapeQueryParameters3D
        {
            Shape = placementShape,
            Transform = new(basis, point + Vector3.Up * prop.Height * .5f), CollisionMask = 3u,
            Exclude = new global::Godot.Collections.Array<Rid> { prop.GetRid() }, Margin = .002f
        };
        var placementOverlap = _camera.GetWorld3D().DirectSpaceState.IntersectShape(query, 1);
        using var placementOverlapOwner = (global::Godot.Collections.Array)placementOverlap;
        if (placementOverlap.Count != 0)
        { reason = "Здесь не хватает места"; return false; }
        // A clear target and eye ray do not make the route wide enough for the
        // thing in our hands. Use the same full body sweep as carried motion;
        // the endpoint above already checks overlap with the player as well.
        if (!ClearVolume(prop, prop.GlobalPosition, prop.YawDegrees,
                motion: point - prop.GlobalPosition, margin: .001f)
            && !(onShelf && CanSetBoxOnShelf(prop, point)))
        {
            reason = IsShelfBox(prop) ? "Шкатулка не проходит. Отступите на шаг." : "Предмет не проходит к этой опоре";
            return false;
        }
        reason = string.Empty;
        return true;
    }

    private void Feedback(string message)
    {
        _feedback = message;
        _feedbackUntil = message.Length == 0 ? 0 : Time.GetTicksMsec() + 1800;
    }

    public void ApplyWorldState() => ApplyWorldState(registerItems: true);

    // Saved props are already runtime data. Project their physical positions
    // before vehicle validation without registration or any new game command.
    internal void ProjectLoadedState()
    {
        if (!IsInsideTree()) return;
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        _player = player is not null && GodotObject.IsInstanceValid(player)
            && player.IsInsideTree() && !player.IsQueuedForDeletion() ? player : null;
        _camera = _player?.GetNodeOrNull<Camera3D>("Head/Camera3D");
        _lastProjection = null;
        _movementObstructedUntil = 0;
        _heldPoseValid = false;
        _heldPoseItem = null;
        _approvedHeldPose = null;
        ApplyWorldState(registerItems: false);
    }

    private bool SameProjectionInputs(JsonElement previous, JsonElement current)
    {
        // Compare whole records so new fields on a carried item cannot silently
        // bypass restoration. A deleted record restores its authored defaults.
        bool Unchanged(string key)
        {
            var hadRecord = previous.TryGetProperty(key, out var before);
            var hasRecord = current.TryGetProperty(key, out var after);
            return hadRecord == hasRecord && (!hadRecord || JsonElement.DeepEquals(before, after));
        }

        foreach (var prop in _props)
            if (!Unchanged(prop.ItemId)) return false;
        foreach (var tool in _tools)
        foreach (var target in tool.Targets)
            if (!Unchanged(target.StateKey)) return false;
        foreach (var mechanism in _mechanisms)
            if (!Unchanged(mechanism.StateKey)) return false;
        return true;
    }

    private void ApplyWorldState(bool registerItems)
    {
        var session = registerItems ? _bridge?.SessionIdentity : _bridge?.ProjectionSessionIdentity;
        if (!IsInsideTree() || session is null || _bridge is null) return;
        if (registerItems && !ReferenceEquals(_registeredSession, session))
        {
            if (!_registering) _ = RegisterSessionAsync(session);
            return;
        }
        var props = _bridge.SelectWorldProps();
        // The runtime shares an immutable snapshot between commits. A second
        // notification for the same element needs no further work.
        if (_approvedHeldPose is null && _lastProjection is { } previous)
        {
            if (props.Equals(previous)) return;
            if (SameProjectionInputs(previous, props))
            {
                _lastProjection = props;
                // Another owner may have changed a nearby obstacle. Retain the
                // ordinary clearance checks without resetting the whole yard.
                if (_held is not null)
                {
                    _placementPreviewUntil = 0;
                    UpdateHeld();
                }
                return;
            }
        }
        _lastProjection = props;
        _placementPreviewUntil = 0;
        var previousHeldId = _held?.ItemId;
        var previousHeldPosition = _held?.GlobalPosition;
        _held = null;
        foreach (var prop in _props) prop.ResetToAuthored();
        // Reset source-dependent concealment before projecting a moved item.
        // A loaded held/placed axe cannot remain hidden under its old snow.
        foreach (var tool in _tools) tool.RestoreResults(props);
        foreach (var prop in _props)
        {
            if (!props.TryGetProperty(prop.ItemId, out var record)) continue;
            var state = record.TryGetProperty("state", out var value) ? value.GetString() : null;
            var yaw = record.TryGetProperty("yaw", out var angle) ? angle.GetSingle() : prop.YawDegrees;
            if (state == "held")
            {
                if (_held is not null) throw new InvalidOperationException("Snapshot has more than one carried item.");
                prop.Take();
                prop.Rotate(yaw - prop.YawDegrees);
                _held = prop;
            }
            else if (state is "placed" or "combined"
                && record.TryGetProperty("x", out var x) && record.TryGetProperty("y", out var y) && record.TryGetProperty("z", out var z))
            {
                var point = new Vector3(x.GetSingle(), y.GetSingle(), z.GetSingle());
                // A box left on the old bench or outside the new walls
                // stays at its authored spot on the table. Custody is unchanged.
                if (!IsShelfBox(prop) || W05Controller.ContainsBoxPlacement(point))
                    prop.Place(point, yaw, state == "combined");
            }
            else if (state == "attached") prop.SetConcealed(true);
            if (record.TryGetProperty("light", out var light)) prop.SetLight(light.GetBoolean());
            if (record.TryGetProperty("zone", out var zone)) prop.PlacementZone = zone.GetString() ?? string.Empty;
            prop.IsWarm = record.TryGetProperty("warm", out var warm) && warm.ValueKind == JsonValueKind.True;
            prop.SetHook(record.TryGetProperty("hook", out var hook) && hook.ValueKind == JsonValueKind.True);
            prop.AssemblyKey = record.TryGetProperty("assembly", out var assembly) ? assembly.GetString() ?? string.Empty : string.Empty;
        }
        foreach (var mechanism in _mechanisms) mechanism.Restore(props);
        if (previousHeldId != _held?.ItemId) _movementObstructedUntil = 0;
        if (_held is not null && _approvedHeldPose is { } approved && approved.ItemId == _held.ItemId)
        {
            // Use the exact pose whose whole pickup/assembly path was checked.
            // Selecting another free endpoint here would bypass that proof.
            _held.HoldAt(approved.Position);
            _heldOwnerFeetAtPose = _player?.GlobalPosition ?? Vector3.Zero;
            _heldPoseValid = true;
            _heldPoseItem = _held.ItemId;
            _heldPlayerTransformRevision = _player?.PresentationTransformRevision ?? -1;
            _approvedHeldPose = null;
        }
        else if (_held is not null && _heldPoseValid && previousHeldId == _held.ItemId
            && previousHeldPosition is { } heldPosition) _held.HoldAt(heldPosition);
        ApplyZonePresentation();
        if (_held is null) { _heldPoseItem = null; _heldPoseValid = false; _gripSeatItem = string.Empty; _gripSeatMetres = 0f; }
        UpdateHeld();
    }

    public void SetZonePresentation(string zoneId, bool exterior)
    {
        _zoneId = zoneId;
        _exterior = exterior;
        _movementObstructedUntil = 0;
        _placementPreviewUntil = 0;
        ApplyZonePresentation();
    }

    private void ApplyZonePresentation()
    {
        foreach (var prop in _props)
            prop.SetPresentationEnabled(prop.State == CarryableProp.CarryState.Held
                || (string.IsNullOrEmpty(prop.PlacementZone) ? _exterior : prop.PlacementZone == _zoneId));
        foreach (var tool in _tools)
        foreach (var target in tool.Targets) target.SetWorldEnabled(_exterior);
        var family = _bridge?.IsPhotoWorldsCampaign == true;
        foreach (var mechanism in _mechanisms)
        {
            // Disable only the thin interaction surface. A returned hook or
            // board keeps its own body and must be reachable through the rest.
            var inZone = string.IsNullOrEmpty(mechanism.ZoneId) ? _exterior : mechanism.ZoneId == _zoneId;
            var available = mechanism.StateKey switch
            {
                "yard/high-shelf-box" when family => !mechanism.Solved && _held?.Kind == CarryableProp.ItemKind.Pole,
                "yard/board-rest" when family => !mechanism.Solved && _held?.Kind == CarryableProp.ItemKind.Board,
                "yard/hook-rest" when family => !mechanism.Solved && _held is { Kind: CarryableProp.ItemKind.Pole, HasHook: true },
                _ => mechanism.Action != YardMechanism.Operation.WarmCloth || _held?.Kind == CarryableProp.ItemKind.Cloth
            };
            mechanism.SetWorldEnabled(inZone && available);
        }
    }

    private async Task RegisterSessionAsync(object session)
    {
        _registering = true;
        _movementObstructedUntil = 0;
        try
        {
            await _bridge!.RegisterWorldItemsAsync(ItemIds);
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || !ReferenceEquals(session, _bridge.SessionIdentity)) return;
            _registeredSession = session;
            _lastProjection = null;
            _heldPoseValid = false;
            _heldPoseItem = null;
            ApplyWorldState();
        }
        catch (Exception error) { GD.PushWarning($"carry: registration failed: {error.Message}"); }
        finally { _registering = false; }
    }

    private static JsonArray Transfer(CarryableProp prop, string from, string to) => new()
    {
        new JsonObject { ["op"] = "transfer", ["itemId"] = prop.ItemId, ["fromOwnerId"] = from, ["toOwnerId"] = to }
    };

    private static JsonObject Placement(CarryableProp prop, string state, Vector3? point = null, float? yaw = null)
    {
        var record = new JsonObject { ["propId"] = prop.ItemId, ["state"] = state };
        if (point is { } p) { record["x"] = p.X; record["y"] = p.Y; record["z"] = p.Z; }
        if (yaw is { } angle) record["yaw"] = angle;
        return record;
    }
}
