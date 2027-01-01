using System;
using System.Collections.Generic;
using Godot;
using Urman.Core.Persistence;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    private const string ForestGroupObservationInteractionId = "urman.fullgame:interaction/pw-forest-group";
    private const string ForestBeyondFrameInteractionId = "urman.fullgame:interaction/pw-forest-photographer";
    private const string ForestShuraleInteractionId = "urman.fullgame:interaction/pw-forest-shurale";
    private const string ForestReturnInteractionId = "urman.fullgame:interaction/pw-forest-return";
    private const string HousePhotoEntryInteractionId = "urman.fullgame:interaction/pw-enter-house";
    private const string ForestSceneId = "urman.fullgame:scene/pw-forest";
    private const string BankCopySourceInteractionId = "urman.fullgame:interaction/pw-bank-copy-source";
    private const string BankCopyPermissionInteractionId = "urman.fullgame:interaction/pw-bank-copy-permission";
    private const string AlsuBeforeW04InteractionId = "urman.fullgame:interaction/pw-alsu-before-w04-talk";
    private const string CouncilOfficeDoorInteractionId = "urman.chapter1:local/council/office";
    private static readonly Vector2[] ObjectiveArrow = [new(0, -20), new(12, 14), new(0, 7), new(-12, 14)];
    private sealed record HomeApproach(Act1ConnectedWorld World, Vector2[] Walk, Vector2 RearPin,
        Vector2 ShedDoor, Aabb OpenLeaf);
    private HomeApproach? _homeApproach;
    private Control? _objectiveMarker;
    private Polygon2D? _objectiveMarkerGlyph;
    private Polygon2D? _objectiveMarkerOutline;
    private PanelContainer? _objectiveMarkerLabelPlate;
    private MarginContainer? _objectiveMarkerInset;
    private Label? _objectiveMarkerLabel;
    private Node3D? _objectiveMarkerTarget;
    private Node3D? _objectiveMarkerSchool;
    private PlayerMission? _objectiveMarkerMission;
    private object? _objectiveMarkerSession;
    private string? _objectiveMarkerScene;
    private string? _objectiveMarkerZone;
    private double _objectiveMarkerRetry;
    private double _objectiveMarkerWaypointRefresh;
    private bool _objectiveMarkerUsingAnchor;
    private bool _objectiveMarkerTargetResolved;
    private bool _objectiveBookPrompt;
    private bool _objectiveMarkerWaypointResolved, _objectiveMarkerLastInspectionTarget, _objectiveMarkerDisplayedInspectionTarget;
    private AccessibilitySettingsSnapshot? _objectiveMarkerSettings;
    private Vector3 _objectiveMarkerWaypoint;
    private string? _objectiveMarkerWaypointLabel, _objectiveMarkerDisplayedName;
    private int _objectiveMarkerDistance = -1, _objectiveMarkerDisplayedDistance = -1;
    private Vector2 _objectiveMarkerViewportSize = new(-1, -1);
    private float _objectiveMarkerScale = -1, _objectiveMarkerGlyphRotation = float.NaN,
        _objectiveMarkerGlyphScale = -1;

    private void UpdateObjectiveMarker(double delta)
    {
        var bridge = _bridge;
        var player = _player;
        if (_mission is not { } mission || bridge is null || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is not { } session
            || player is null || !GodotObject.IsInstanceValid(player) || !player.IsInsideTree()
            || !GodotObject.IsInstanceValid(_main) || !_main.IsInsideTree()
            || RouteCueBlockedByModal() || MainMenuVisible || IntroVisible || _endingShown
            || _introReplay || _photoWorldReplay || player.SessionTransitionActive || player.VehicleControlled
            || GetTree().Paused || WatchingPhotoAnswer() || FacingForestEncounter())
        {
            HideObjectiveMarker();
            return;
        }

        if (!Equals(_objectiveMarkerMission, mission) || !ReferenceEquals(_objectiveMarkerSession, session)
            || _objectiveMarkerScene != bridge.ActiveSceneId || _objectiveMarkerZone != bridge.CurrentZoneId)
        {
            _objectiveMarkerMission = mission;
            _objectiveMarkerSession = session;
            _objectiveMarkerScene = bridge.ActiveSceneId;
            _objectiveMarkerZone = bridge.CurrentZoneId;
            _objectiveMarkerTarget = null;
            _objectiveMarkerUsingAnchor = false;
            _objectiveMarkerRetry = 0;
            _objectiveMarkerWaypointResolved = false;
            _objectiveMarkerWaypointRefresh = 0;
        }

        var camera = GetViewport().GetCamera3D();
        if (camera is null || camera != player.GetNodeOrNull<Camera3D>("Head/Camera3D")
            || (!string.IsNullOrWhiteSpace(mission.TargetZoneId) && mission.TargetZoneId != bridge.CurrentZoneId))
        {
            HideObjectiveMarker();
            return;
        }

        var previousTarget = _objectiveMarkerTarget;
        var targetCurrent = ObjectiveMarkerTargetAvailable(_objectiveMarkerTarget, mission, _objectiveMarkerUsingAnchor);
        if (!targetCurrent || (_objectiveMarkerUsingAnchor && !string.IsNullOrWhiteSpace(mission.InteractionId)))
        {
            if (!targetCurrent)
            {
                _objectiveMarkerTarget = null;
                _objectiveMarkerWaypointResolved = false;
            }
            _objectiveMarkerRetry -= delta;
            if (_objectiveMarkerRetry <= 0)
            {
                _objectiveMarkerRetry = .75;
                _objectiveMarkerTarget = ResolveObjectiveMarkerTarget(mission, out _objectiveMarkerUsingAnchor);
            }
        }
        if (!ReferenceEquals(previousTarget, _objectiveMarkerTarget)) _objectiveMarkerWaypointResolved = false;
        if (_objectiveMarkerTarget is not { } target)
        {
            HideObjectiveMarker();
            return;
        }
        // Stop directing the player towards a stance once the action is in reach.
        if (player.ShowingInteractionPrompt(mission.InteractionId))
        {
            HideObjectiveMarker(targetResolved: true);
            return;
        }
        // A usable door already has its own action prompt. Its target can
        // sit several metres behind the threshold, on the other floor.
        if (player.FocusedInteractionId == mission.InteractionId
            && (mission.InteractionId is "urman.fullgame:interaction/pw-home-enter-house"
                    or "urman.chapter1:interaction/arrival-enter-house"
                || (bridge.CurrentZoneId == "house_old_pc" && target.Name == "HouseExit"))
            && target is InteractionTarget door && door.IsAvailable())
        {
            HideObjectiveMarker(targetResolved: true);
            return;
        }
        _objectiveMarkerTargetResolved = true;

        EnsureObjectiveMarker();
        var settings = player.Accessibility;
        if (!Equals(_objectiveMarkerSettings, settings))
        {
            _objectiveMarkerSettings = settings;
            _objectiveMarker!.Theme = UrmanUiTheme.For(settings);
            UrmanUiTheme.ApplyWorldText(_objectiveMarkerLabel!, settings, UrmanUiTheme.Size.Button);
            var colours = UrmanUiTheme.Colours(settings);
            _objectiveMarkerGlyph!.Color = colours.Focus;
            _objectiveMarkerOutline!.Color = colours.InkSunken;
        }

        var scale = Mathf.Clamp((float)settings.TextScale, .8f, 1.6f);
        var viewportSize = GetViewport().GetVisibleRect().Size;
        if (viewportSize.X < 160 || viewportSize.Y < 160)
        {
            HideObjectiveMarker();
            return;
        }
        var label = _objectiveMarkerLabel!;
        _objectiveMarkerWaypointRefresh -= delta;
        if (!_objectiveMarkerWaypointResolved || _objectiveMarkerWaypointRefresh <= 0)
        {
            var name = string.IsNullOrWhiteSpace(mission.TargetLabel) ? mission.Title : mission.TargetLabel;
            var destination = target.GlobalPosition;
            _objectiveBookPrompt = false;
            var waypoint = TryGetPhotoWorldObjectiveWaypoint(mission, bridge, player, target,
                out var routePoint, out var routeLabel, out var routeDistance, out var inspectionTarget);
            if (!waypoint)
            {
                waypoint = TryGetPublicBuildingObjectiveWaypoint(mission, player.GlobalPosition, player.BodyRadius,
                    out routePoint, out routeLabel);
                if (!waypoint && mission.InteractionId is BankCopySourceInteractionId or BankCopyPermissionInteractionId
                    && CouncilPhotoCopyPresence.IsCouncilRoute(bridge))
                {
                    // Never fall back to a straight marker through the council walls
                    // if an authored approach or office waypoint cannot be resolved.
                    HideObjectiveMarker();
                    return;
                }
                waypoint = waypoint
                    || (bridge.CurrentZoneId == "village_day" && mission.TargetZoneId == "village_day"
                        && (destination.X < 4f || mission.InteractionId == PhotoBankApproachPresence.EnterBankInteractionId)
                        && _main.ConnectedWorld is { } village
                        && (village.Market?.TryGetExitWaypoint(player.GlobalPosition, out routePoint, out routeLabel) == true
                            || village.TryGetSquareStreetWaypoint(player.GlobalPosition, out routePoint, out routeLabel)))
                    || TryGetHomeYardExitObjectiveWaypoint(mission, player.GlobalPosition, out routePoint, out routeLabel,
                        out routeDistance)
                    || TryGetPhotoBankObjectiveWaypoint(mission, player.GlobalPosition, destination, out routePoint, out routeLabel, out routeDistance)
                    || TryGetSchoolObjectiveWaypoint(mission, player.GlobalPosition, player.BodyRadius, out routePoint, out routeLabel)
                    || TryGetForestBridgeObjectiveWaypoint(mission, player.GlobalPosition, player.BodyRadius, out routePoint, out routeLabel)
                    || TryGetSchoolToForestStreetWaypoint(mission, player.GlobalPosition, out routePoint, out routeLabel)
                    || TryGetHomeObjectiveWaypoint(mission, player.GlobalPosition, out routePoint, out routeLabel, out routeDistance);
            }
            if (waypoint)
            {
                destination = routePoint;
                name = routeLabel;
            }
            _objectiveMarkerWaypoint = destination;
            _objectiveMarkerWaypointLabel = name;
            _objectiveMarkerLastInspectionTarget = inspectionTarget;
            _objectiveMarkerDistance = inspectionTarget ? -1
                : Mathf.CeilToInt(routeDistance ?? player.GlobalPosition.DistanceTo(destination));
            _objectiveMarkerWaypointResolved = true;
            _objectiveMarkerWaypointRefresh = .1;
        }
        var destinationName = _objectiveMarkerWaypointLabel ?? mission.Title;
        var currentDestination = _objectiveMarkerWaypoint;
        var inspection = _objectiveMarkerLastInspectionTarget;
        // For small objects within reach indicate pitch too. From the near
        // edge of the table a heading alone points at the wall beyond it.
        Vector2? closeAim = null;
        if (mission.InteractionId is W05Controller.OrderInteractionId or W05Controller.BoxInteractionId
            && inspection && camera.IsPositionInFrustum(currentDestination))
            closeAim = camera.UnprojectPosition(currentDestination) - viewportSize * .5f;
        if (mission.InteractionId is PhotoBankApproachPresence.EnterBankInteractionId
                or PhotoBankApproachPresence.WinterPilesInteractionId
                or PhotoBankApproachPresence.VerifyBankInteractionId
                or PhotoWorldEpiloguePresence.TakeNowInteractionId or HousePhotoEntryInteractionId
                or "urman.fullgame:interaction/pw-water-encounter"
            && inspection && !camera.IsPositionBehind(currentDestination))
            closeAim = camera.UnprojectPosition(currentDestination) - viewportSize * .5f;
        if (mission.InteractionId is BankCopySourceInteractionId or BankCopyPermissionInteractionId
            && currentDestination.IsEqualApprox(target.GlobalPosition) && player.WithinInteractionReach(currentDestination, .08f))
        {
            inspection = true;
            destinationName = "Схема на столе";
            if (camera.IsPositionInFrustum(currentDestination))
                closeAim = camera.UnprojectPosition(currentDestination) - viewportSize * .5f;
        }
        if (bridge.ActiveSceneId == ForestSceneId && mission.InteractionId is
            (ForestShuraleInteractionId or "urman.fullgame:interaction/pw-forest-bag-release")
            && target is InteractionTarget && player.WithinInteractionReach(target.GlobalPosition, .30f)
            && camera.IsPositionInFrustum(target.GlobalPosition))
        {
            closeAim = camera.UnprojectPosition(target.GlobalPosition) - viewportSize * .5f;
            destinationName = mission.InteractionId == ForestShuraleInteractionId ? "Незнакомец" : "Петля на корне";
            inspection = true;
        }
        var seatedGulsina = mission.Id == "epilogue-talk" && target.GetParent() is PhotoWorldEpiloguePresence;
        if (bridge.CurrentZoneId == "house_old_pc"
            && _main.ConnectedWorld?.GetZoneInstance("house_old_pc") is { } familyRoom
            && (seatedGulsina || IsGulsinaTarget(familyRoom.ToLocal(target.GlobalPosition)))
            && Act1ConnectedWorld.InFamilyHall(familyRoom.ToLocal(player.GlobalPosition)))
        {
            // The epilogue capsule follows her chair and is already at chest height.
            var chest = seatedGulsina ? target.GlobalPosition : target.GlobalPosition + Vector3.Up * .4f;
            if (player.WithinInteractionReach(chest, seatedGulsina ? .37f : .30f))
            {
                currentDestination = chest;
                if (camera.IsPositionInFrustum(chest))
                    closeAim = camera.UnprojectPosition(chest) - viewportSize * .5f;
                destinationName = "Гөлсинә";
                inspection = true;
            }
        }
        if (mission.InteractionId == "urman.fullgame:interaction/pw-book-handoff"
            && target.Name == "PhotoWorldFamilyBookTarget"
            && target.GetNodeOrNull<CollisionShape3D>("OpenTablecloth") is { } cloth)
        {
            var surface = camera.GlobalPosition.DistanceSquaredTo(cloth.GlobalPosition)
                < camera.GlobalPosition.DistanceSquaredTo(target.GlobalPosition) ? cloth.GlobalPosition : target.GlobalPosition;
            if (player.WithinInteractionReach(surface, .12f) && camera.IsPositionInFrustum(surface))
            {
                closeAim = camera.UnprojectPosition(surface) - viewportSize * .5f;
                destinationName = "Место для альбома";
                inspection = true;
            }
        }
        if (mission.InteractionId is ("urman.fullgame:interaction/pw-house-photo-source"
                or "urman.fullgame:interaction/pw-water-photo-source")
            && currentDestination.IsEqualApprox(target.GlobalPosition)
            && player.WithinInteractionReach(currentDestination, 0f))
        {
            var paper = currentDestination - Vector3.Up * ArrivalPersonalProps.EnvelopeTargetLift;
            if (camera.IsPositionInFrustum(paper))
            {
                // Both envelopes fit in the same glance. Pin the existing
                // arrow above the right one until its actual E prompt appears.
                var screen = camera.UnprojectPosition(paper);
                if (screen.X > 26f * scale && screen.X < viewportSize.X - 26f * scale
                    && screen.Y > 172f * scale && screen.Y < viewportSize.Y - 62f * scale)
                {
                    _objectiveMarkerLabelPlate!.Visible = false;
                    _objectiveMarkerGlyph!.Visible = _objectiveMarkerOutline!.Visible = true;
                    _objectiveMarkerGlyph.Position = _objectiveMarkerOutline.Position = Vector2.Zero;
                    SetObjectiveBearingGlyph(Mathf.Pi, .72f * scale);
                    _objectiveMarker!.Position = screen - Vector2.Down * 42f * scale;
                    _objectiveMarker.Visible = !SideQuestBannerUi.HasVisibleToast;
                    _objectiveMarkerDisplayedName = null;
                    return;
                }
                closeAim = screen - viewportSize * .5f;
                destinationName = target.Name == "WaterPhotoSourceTarget" ? "Бежевый конверт" : "Голубой конверт";
                inspection = true;
            }
        }
        _objectiveMarkerLabelPlate!.Visible = true;
        // Observation markers point at what to look at from here, not where to walk.
        var distance = _objectiveMarkerDistance;
        var textChanged = _objectiveMarkerDisplayedName != destinationName || _objectiveMarkerDisplayedInspectionTarget != inspection
            || _objectiveMarkerDisplayedDistance != distance;
        if (textChanged)
        {
            label.Text = inspection ? destinationName : $"{destinationName} · {distance} м";
            _objectiveMarkerDisplayedName = destinationName;
            _objectiveMarkerDisplayedInspectionTarget = inspection;
            _objectiveMarkerDisplayedDistance = distance;
        }

        var cameraForward3 = -camera.GlobalBasis.Z;
        var forward = new Vector2(cameraForward3.X, cameraForward3.Z);
        if (forward.LengthSquared() < .001f)
        {
            var playerForward3 = -player.GlobalBasis.Z;
            forward = new Vector2(playerForward3.X, playerForward3.Z);
        }
        if (forward.LengthSquared() < .001f) forward = Vector2.Up;
        forward = forward.Normalized();
        var right = new Vector2(-forward.Y, forward.X);
        var toDestination = new Vector2(currentDestination.X - player.GlobalPosition.X,
            currentDestination.Z - player.GlobalPosition.Z);
        var bearing = toDestination.LengthSquared() < .001f
            ? Vector2.Up
            : new Vector2(right.Dot(toDestination), -forward.Dot(toDestination));
        if (closeAim is { } aim) bearing = aim;
        if (bearing.LengthSquared() < .001f) bearing = Vector2.Up;
        _objectiveMarkerGlyph!.Visible = _objectiveMarkerOutline!.Visible = !_objectiveBookPrompt;
        if (!_objectiveBookPrompt) SetObjectiveBearingGlyph(bearing.Angle() + Mathf.Pi / 2f, .92f * scale);
        if (textChanged || _objectiveMarkerViewportSize != viewportSize || !Mathf.IsEqualApprox(_objectiveMarkerScale, scale))
        {
            // Reserve digits so counting down through 10 m does not make
            // the bearing jump. Short names need no empty sidebar.
            var measured = inspection ? destinationName : $"{destinationName} · {(distance >= 100 ? "888" : "88")} м";
            var lineWidth = label.GetThemeFont("font").GetStringSize(measured, fontSize: label.GetThemeFontSize("font_size")).X;
            // Keep the entire rotating arrow on the subtitle backing. Against
            // bare branches its outline alone was easily lost at the top edge.
            var inset = _objectiveBookPrompt ? 0 : Mathf.CeilToInt(50f * scale);
            _objectiveMarkerInset!.AddThemeConstantOverride("margin_left", inset);
            var desiredWidth = Mathf.Ceil(lineWidth) + UrmanUiTheme.Space.L * 2 + inset + 4f;
            var plateWidth = Mathf.Min(Mathf.Max(204f * scale, desiredWidth), viewportSize.X - 32f);
            var textWidth = Mathf.Max(1f, plateWidth - UrmanUiTheme.Space.L * 2 - inset);
            var labelHeight = Mathf.Max(28f * scale, 54f * scale - UrmanUiTheme.Space.M * 2);
            label.CustomMinimumSize = new Vector2(textWidth, labelHeight);
            label.CustomMaximumSize = new Vector2(textWidth, labelHeight);
            label.AutowrapMode = TextServer.AutowrapMode.Off;
            var height = labelHeight + UrmanUiTheme.Space.M * 2;
            _objectiveMarkerLabelPlate!.Size = new Vector2(plateWidth, height);
            _objectiveMarkerLabelPlate.Position = new Vector2(-plateWidth / 2f, 0f);
            _objectiveMarkerGlyph!.Position = _objectiveMarkerOutline!.Position =
                new Vector2(-plateWidth / 2f + UrmanUiTheme.Space.L + inset * .38f, height * .5f);
            _objectiveMarker!.Position = new Vector2(viewportSize.X / 2f, 22f * scale);
            _objectiveMarkerViewportSize = viewportSize;
            _objectiveMarkerScale = scale;
        }
        _objectiveMarker!.Visible = !SideQuestBannerUi.HasVisibleToast;
    }

    private bool TryGetPhotoWorldObjectiveWaypoint(PlayerMission mission, RuntimeBridge bridge,
        FirstPersonController player, Node3D target,
        out Vector3 waypoint, out string label, out float? routeDistance, out bool inspectionTarget)
    {
        waypoint = default;
        label = string.Empty;
        routeDistance = null;
        inspectionTarget = false;
        var playerPosition = player.GlobalPosition;
        if (mission.InteractionId == PhotoWorldEpiloguePresence.TakeNowInteractionId
            && _objectiveMarkerUsingAnchor && player.IsOnFloor()
            && target.GetParent() is PhotoWorldEpiloguePresence family
            && Act1ConnectedWorld.InFamilyHall(family.ToLocal(playerPosition))
            && playerPosition.DistanceSquaredTo(target.GlobalPosition) <= 1.15f * 1.15f
            && family.GetNodeOrNull<InteractionTarget>(PhotoWorldEpiloguePresence.TakeNowTargetName) is { } frameTarget)
        {
            waypoint = frameTarget.GlobalPosition + Vector3.Up * .22f;
            label = "Наведите на стол";
            inspectionTarget = true;
            return true;
        }
        if (bridge.CurrentZoneId == "house_old_pc" && mission.TargetZoneId == "house_old_pc"
            && _main.ConnectedWorld?.GetZoneInstance("house_old_pc") is { } home
            && TryGetHomeStoreyWaypoint(home, playerPosition, target, out waypoint, out label, out routeDistance))
            return true;
        if (mission.InteractionId == RuntimeBridge.PhotoBookForestEntryInteractionId
            && bridge.CurrentZoneId == "house_old_pc" && target.Name == "PhotoWorldForestEntryTarget")
        {
            // From the left end of the cloth the album is already usable
            // across the table. Don't send the player around to the other end.
            var near = playerPosition.DistanceSquaredTo(target.GlobalPosition) <= 3f * 3f;
            var inView = near || (target.GetParent() is Node3D room
                && Act1ConnectedWorld.InFamilyHall(room.ToLocal(playerPosition))
                && GetViewport().GetCamera3D()?.IsPositionInFrustum(target.GlobalPosition) == true);
            _objectiveBookPrompt = inView && bridge.CanEnterPhotoBookForest(out _);
            if (!near && !_objectiveBookPrompt) return false;
            waypoint = target.GlobalPosition;
            inspectionTarget = true;
            label = _objectiveBookPrompt
                ? $"{InputBindingService.ActionHint("journal", player.CurrentInputDevice == "gamepad")} Открыть «Люди у леса»"
                : "Альбом на столе";
            return true;
        }
        var commonEntry = mission.InteractionId == PhotoBankApproachPresence.CommonPhotoEntryInteractionId;
        if ((commonEntry || mission.InteractionId == PhotoBankApproachPresence.RiverPhotoEntryInteractionId)
            && bridge.CurrentZoneId == "village_day")
        {
            var winterBank = target.GetParent() as PhotoBankApproachPresence
                ?? target.GetParent()?.GetNodeOrNull<PhotoBankApproachPresence>("PhotoBankApproachPresence");
            if (winterBank is not null && winterBank.TryGetBankPhotoEntryFrame(commonEntry, out var stance, out var piles)
                && playerPosition.DistanceSquaredTo(stance.GlobalPosition) <= 36f)
            {
                if (!player.IsOnFloor())
                {
                    waypoint = stance.GlobalPosition;
                    label = "Встаньте на берегу у трёх свай";
                    return true;
                }
                if (!commonEntry && !player.WithinInteractionReach(piles.GlobalPosition, 0f))
                {
                    waypoint = winterBank.PilesLookout(stance);
                    label = "К перилам у мостков";
                    return true;
                }
                waypoint = piles.GlobalPosition;
                inspectionTarget = true;
                // The shared physical guard performs the support query only once,
                // only near this active entry and after the player faces its subject.
                // The actual transition still owns CanPreparePhotoVisit validation.
                if (!RuntimeBridge.IsFacingPhotoBookEntry(player, waypoint))
                    label = commonEntry ? "Повернитесь к воде" : "Повернитесь к старой свае";
                else if (bridge.CanEnterPhotoBookPhoto(commonEntry ? "P-COMMON" : "P-WATER", out var reason))
                {
                    _objectiveBookPrompt = true;
                    var title = commonEntry ? "Дом за рекой" : "Дети у мостков";
                    label = $"{InputBindingService.ActionHint("journal", player.CurrentInputDevice == "gamepad")} Открыть «{title}»";
                }
                else
                {
                    waypoint = stance.GlobalPosition;
                    label = reason;
                    inspectionTarget = false;
                }
                return true;
            }
        }

        if (mission.InteractionId is (PhotoBankApproachPresence.EnterBankInteractionId
                or PhotoBankApproachPresence.WinterPilesInteractionId
                or PhotoBankApproachPresence.VerifyBankInteractionId)
            && target.GetParent() is PhotoBankApproachPresence bank
            && bank.TryGetPilesObservationObjective(bridge.SessionIdentity, player, mission.InteractionId,
                out waypoint, out label, out inspectionTarget))
            return true;
        (string Node, string TurnCue)? entryWitness = mission.InteractionId switch
        {
            RuntimeBridge.PhotoBookForestEntryInteractionId => ("ForestPhotoEntryTarget", "Повернитесь к трём стволам"),
            HousePhotoEntryInteractionId => ("HousePhotoEntryTarget", "Окно с геранью"),
            RuntimeBridge.PhotoBookCellarEntryInteractionId => ("CellarPhotoEntryTarget", "Повернитесь к двери сеней"),
            _ => null
        };
        if (entryWitness is { } entry
            && _objectiveMarkerUsingAnchor && player.IsOnFloor()
            && playerPosition.DistanceSquaredTo(target.GlobalPosition) <=
                (mission.InteractionId == HousePhotoEntryInteractionId ? 36f : 1.2f * 1.2f)
            && target.GetNodeOrNull<InteractionTarget>(entry.Node) is { } witness
            && ObjectiveMarkerTargetAvailable(witness, mission))
        {
            waypoint = witness.GlobalPosition;
            var yardWindow = mission.InteractionId == HousePhotoEntryInteractionId;
            _objectiveBookPrompt = RuntimeBridge.IsFacingPhotoBookEntry(player, waypoint)
                && (!yardWindow || GetViewport().GetCamera3D() is { } view
                    && (-view.GlobalBasis.Z).Dot((waypoint - view.GlobalPosition).Normalized()) > .98f
                    && bridge.CanEnterPhotoBookPhoto("P-HOUSE", out _));
            label = _objectiveBookPrompt
                ? $"{InputBindingService.ActionHint("journal", player.CurrentInputDevice == "gamepad")} {(yardWindow ? witness.Prompt : "Открыть книгу")}"
                : entry.TurnCue;
            inspectionTarget = true;
            return true;
        }

        if (mission.Id == "world-common-note"
            && _main.GetNodeOrNull<W04Controller>("ZoneHost/W04") is { } hill
            && hill.TryGetHillPhotoTarget(player, out waypoint, out label, out inspectionTarget, out _objectiveBookPrompt))
            return true;
        if (mission.Id is "world-common-exit" or "world-river-exit" or "world-house-exit" && mission.BookAction == PlayerBookAction.Return
            && bridge.CanReturnFromPhotoBook(out _))
        {
            waypoint = playerPosition;
            inspectionTarget = _objectiveBookPrompt = true;
            label = $"{InputBindingService.ActionHint("journal", player.CurrentInputDevice == "gamepad")} Вернуться через альбом";
            return true;
        }

        if (mission.InteractionId is (W04Controller.RelationsInteractionId or W04Controller.HorizonInteractionId)
            && _main.GetNodeOrNull<W04Controller>("ZoneHost/W04") is { } common
            && GodotObject.IsInstanceValid(common) && common.IsInsideTree() && !common.IsQueuedForDeletion())
            return common.TryGetCommonObservationObjectiveTarget(bridge.PhotoWorldPresentationIdentity,
                mission.InteractionId, player, out waypoint, out label, out inspectionTarget);

        if (mission.InteractionId is (W05Controller.OrderInteractionId or W05Controller.BoxInteractionId or W05Controller.ResponseInteractionId)
            && _main.GetNodeOrNull<W05Controller>("ZoneHost/W05") is { } cellar
            && GodotObject.IsInstanceValid(cellar) && cellar.IsInsideTree() && !cellar.IsQueuedForDeletion())
            return cellar.TryGetCellarObjectiveTarget(bridge.PhotoWorldPresentationIdentity,
                mission.InteractionId, player, out waypoint, out label, out inspectionTarget);

        if (mission.InteractionId is ("urman.fullgame:interaction/pw-water-reflection" or W02Controller.OldApproachInteractionId
                or "urman.fullgame:interaction/pw-water-encounter"
                or "urman.fullgame:interaction/pw-water-return")
            && _main.GetNodeOrNull<W02Controller>("ZoneHost/W02") is { } river
            && GodotObject.IsInstanceValid(river) && river.IsInsideTree() && !river.IsQueuedForDeletion())
        {
            if (mission.InteractionId == "urman.fullgame:interaction/pw-water-reflection")
                return river.TryGetReflectionObjectiveTarget(bridge.PhotoWorldPresentationIdentity, player,
                    out waypoint, out label, out inspectionTarget);
            if (mission.InteractionId == W02Controller.OldApproachInteractionId)
                return river.TryGetOldApproachObjectiveTarget(bridge.PhotoWorldPresentationIdentity, player,
                    target.GlobalPosition, out waypoint, out label, out inspectionTarget);
            return river.TryGetFarPierObjectiveTarget(bridge.PhotoWorldPresentationIdentity, player,
                mission.InteractionId == "urman.fullgame:interaction/pw-water-encounter", out waypoint, out label, out inspectionTarget);
        }

        if (mission.InteractionId is "urman.fullgame:interaction/pw-house-door-left"
            or "urman.fullgame:interaction/pw-house-door-right"
            && _main.GetNodeOrNull<W03Controller>("ZoneHost/W03") is { } house
            && GodotObject.IsInstanceValid(house) && house.IsInsideTree() && !house.IsQueuedForDeletion())
        {
            return house.TryGetHouseDoorObjectiveTarget(bridge.PhotoWorldPresentationIdentity,
                playerPosition, mission.InteractionId == "urman.fullgame:interaction/pw-house-door-left" ? 0 : 1,
                out waypoint, out label, out inspectionTarget);
        }

        if (mission.InteractionId == ForestShuraleInteractionId && bridge.ActiveSceneId == ForestSceneId
            && target is InteractionTarget && target.GetParent() is Node3D figure)
        {
            // F14 faces the trail. Walk to its near shoulder, clear of the snag,
            // then look at the speaker. His elevated ray target never reaches 0 m.
            var stance = figure.ToGlobal(new Vector3(.65f, 0f, -2.25f));
            var toFigure = playerPosition - figure.GlobalPosition;
            if (toFigure.LengthSquared() <= 5f * 5f && toFigure.LengthSquared() < playerPosition.DistanceSquaredTo(stance))
            {
                // A side approach already has a clear line to the speaker.
                // Don't count metres past him to the opposite shoulder.
                waypoint = figure.GlobalPosition;
                inspectionTarget = player.WithinInteractionReach(target.GlobalPosition, .30f);
                label = "Незнакомец";
                return true;
            }
            inspectionTarget = playerPosition.DistanceSquaredTo(stance) <= .65f * .65f;
            waypoint = inspectionTarget ? target.GlobalPosition : stance;
            label = inspectionTarget ? "Посмотрите на незнакомца" : "Незнакомец у корней";
            return true;
        }

        if (mission.InteractionId == ForestGroupObservationInteractionId
            && bridge.ActiveSceneId == ForestSceneId
            && _main.GetNodeOrNull<W01Controller>("ZoneHost/W01") is { } cameraForest
            && GodotObject.IsInstanceValid(cameraForest) && cameraForest.IsInsideTree() && !cameraForest.IsQueuedForDeletion())
        {
            return cameraForest.TryGetForestCameraBackObjectiveTarget(
                bridge.PhotoWorldPresentationIdentity, playerPosition,
                out waypoint, out label, out inspectionTarget);
        }

        if (mission.InteractionId is not (ForestBeyondFrameInteractionId or ForestReturnInteractionId)
            || bridge.ActiveSceneId != ForestSceneId
            || _main.GetNodeOrNull<W01Controller>("ZoneHost/W01") is not { } forest
            || !GodotObject.IsInstanceValid(forest) || !forest.IsInsideTree() || forest.IsQueuedForDeletion())
            return false;

        if (mission.InteractionId == ForestReturnInteractionId)
            return forest.TryGetForestExitObjectiveTarget(bridge.PhotoWorldPresentationIdentity, playerPosition,
                out waypoint, out label);

        return forest.TryGetRootPassageObjectiveTarget(bridge.PhotoWorldPresentationIdentity, playerPosition,
            out waypoint, out label, out inspectionTarget);
    }

    private bool TryGetPhotoBankObjectiveWaypoint(PlayerMission mission, Vector3 playerPosition, Vector3 destination,
        out Vector3 waypoint, out string label, out float? routeDistance)
    {
        waypoint = default;
        routeDistance = null;
        label = "Тропа к мосткам";
        if (_bridge?.CurrentZoneId != "village_day" || mission.TargetZoneId != "village_day") return false;
        var returning = mission.InteractionId == "urman.fullgame:interaction/pw-home-enter-house";
        return (returning || mission.InteractionId is (PhotoBankApproachPresence.RiverPhotoEntryInteractionId
                or PhotoBankApproachPresence.CommonPhotoEntryInteractionId or PhotoBankApproachPresence.EnterBankInteractionId))
            && _main.ConnectedWorld is { } village
            && village.TryGetPhotoBankTrailWaypoint(playerPosition, destination, out waypoint, out label, out routeDistance, returning);
    }

    private bool TryGetHomeYardExitObjectiveWaypoint(PlayerMission mission, Vector3 playerPosition,
        out Vector3 waypoint, out string label, out float? routeDistance)
    {
        waypoint = default;
        label = "Калитка";
        routeDistance = null;
        if (_bridge?.CurrentZoneId != "village_day" || mission.TargetZoneId != "village_day"
            || mission.InteractionId is not ("urman.fullgame:interaction/pw-school-copy-source"
                or "urman.fullgame:interaction/pw-school-copy-permission"
                or RuntimeBridge.PhotoBookForestEntryInteractionId
                or PhotoBankApproachPresence.RiverPhotoEntryInteractionId
                or PhotoBankApproachPresence.CommonPhotoEntryInteractionId
                or PhotoBankApproachPresence.EnterBankInteractionId
                or AlsuBeforeW04InteractionId))
            return false;

        return TryGetHomeWalkWaypoint(playerPosition, leaving: true, out waypoint, out label, out routeDistance);
    }

    private bool TryGetForestBridgeObjectiveWaypoint(PlayerMission mission, Vector3 playerPosition, float playerRadius,
        out Vector3 waypoint, out string label)
    {
        waypoint = default;
        label = "Подвесной мост";
        var towardsForest = mission.InteractionId == RuntimeBridge.PhotoBookForestEntryInteractionId;
        if (_bridge?.CurrentZoneId != "village_day" || mission.TargetZoneId != "village_day"
            || (!towardsForest && mission.InteractionId != "urman.fullgame:interaction/pw-home-enter-house")
            || _main.ConnectedWorld is not { SuspensionBridgeBroken: false })
            return false;

        const float x = Act1ConnectedWorld.SuspensionBridgeX;
        var nearRim = Act1ConnectedWorld.GorgeNearRim(x);
        var farRim = Act1ConnectedWorld.GorgeFarRim(x);
        // These are the traversable approach positions on either side of the bridge.
        var nearApproach = nearRim + 3.5f;
        var farApproach = farRim - 3.5f;
        var z = playerPosition.Z;
        var across = Mathf.Abs(playerPosition.X - x);
        if (z < farApproach - 16f || z > nearApproach + 16f || across > 18f
            || (towardsForest ? z <= farApproach : z >= nearApproach)) return false;

        var beforeFence = towardsForest ? z >= nearRim + 1.6f : z <= farRim - 1.6f;
        // Follow the same opening as the physical returns. A player already
        // between them must never be pointed back to the approach.
        var align = beforeFence && across > Act1ConnectedWorld.BridgeClearHalfWidth - playerRadius;
        var entry = towardsForest ? nearApproach : farApproach;
        var exit = towardsForest ? farApproach : nearApproach;
        var approaching = (towardsForest ? z - entry : entry - z) > .35f;
        var destination = approaching ? entry : align ? z : exit;
        waypoint = new Vector3(x, AgentBAct1HeightField.CollisionGround(x, destination) + .05f, destination);
        if (!approaching && !align) label = "Пройдите по мосту";
        return true;
    }

    private bool TryGetSchoolObjectiveWaypoint(PlayerMission mission, Vector3 playerPosition, float playerRadius,
        out Vector3 waypoint, out string label)
    {
        waypoint = default;
        var schoolCopyGoal = mission.InteractionId is
            "urman.fullgame:interaction/pw-school-copy-source" or "urman.fullgame:interaction/pw-school-copy-permission";
        label = schoolCopyGoal ? "Дверь учительской" : "Выход из школы";
        if (_bridge?.CurrentZoneId != "village_day" || (!schoolCopyGoal && mission.TargetZoneId != "village_day"))
            return false;

        if (_objectiveMarkerSchool is null || !GodotObject.IsInstanceValid(_objectiveMarkerSchool)
            || !_objectiveMarkerSchool.IsInsideTree() || _objectiveMarkerSchool.IsQueuedForDeletion()
            || !_main.IsAncestorOf(_objectiveMarkerSchool))
            _objectiveMarkerSchool = _main.ConnectedWorld?.GetNodeOrNull<Node3D>(
                "Act1CoreWorldGreybox/SovkhozSquare/OldSchool");
        var school = _objectiveMarkerSchool;
        if (!ObjectiveMarkerTargetAvailable(school, mission, endpoint: true)) return false;
        var local = school!.ToLocal(playerPosition);
        var connectedWorld = _main.ConnectedWorld;
        // SquareInteriors.School owns the 20 x 11 shell, corridor wall Z2.9 and these four doors.
        const float corridorZ = 4.05f, staffX = -7.8f, roomSideZ = 2.35f, schoolFront = 5.5f;
        const float frontWallThickness = .35f;
        const float closedDoorStandoffZ = 7.35f;
        const float exitPorchZ = 6.3f;
        // The 1.15 m front windows leave only .45 m of centreline clearance
        // after the .35 m player radius; clear the wall plane before crossing piers.
        var safeLateralZ = schoolFront - frontWallThickness - playerRadius;
        var inside = Mathf.Abs(local.X) < 9.65f && Mathf.Abs(local.Z) < 5.15f
            && local.Y > -.2f && local.Y < 3.4f;
        var clearingEntrance = Mathf.Abs(local.X) <= .85f && local.Z >= 5.15f && local.Z < exitPorchZ
            && local.Y > -.2f && local.Y < 3.4f;
        if (schoolCopyGoal && !inside && !clearingEntrance
            && TryGetSchoolStreetApproach(playerPosition, out waypoint, out label)) return true;
        if (!schoolCopyGoal && local.Z >= exitPorchZ && Mathf.Abs(local.X) <= 1.6f
            && connectedWorld?.AddressApproachPath("ACC-ADR-SQUARE-SCHOOL") is { Count: > 0 } schoolExit
            && local.Z < school.ToLocal(schoolExit[0]).Z - .15f)
        {
            waypoint = schoolExit[0];
            label = "Спуститесь по ступеням";
            return true;
        }
        if (!schoolCopyGoal && !inside && !clearingEntrance) return false;
        if (!schoolCopyGoal) label = clearingEntrance ? "Выход из школы" : "Коридор к выходу";
        // Between the two central classroom doors there is no bench to
        // clear. Leave the corridor line as soon as the front opening is safe.
        if (!schoolCopyGoal && (clearingEntrance || local.Z >= corridorZ
                || (Mathf.Abs(local.X) <= .85f && local.Z >= 3.4f))
            && connectedWorld?.TryGetSchoolEntranceObjectivePoint(school, 4.65f, exitPorchZ,
                out var exitPoint, out var exitOpen) == true
            && (exitOpen || local.Z < schoolFront + playerRadius))
        {
            var gapX = school.ToLocal(exitPoint).X;
            // A single leaf leaves only centimetres of lateral play. With
            // both open, the full 1.7 m opening is available.
            var singleLeaf = exitOpen && Mathf.Abs(gapX) > .1f;
            var tolerance = singleLeaf ? .035f : Mathf.Max(.05f, .85f - playerRadius - .12f);
            if (clearingEntrance || Mathf.Abs(local.X - gapX) <= tolerance)
            {
                waypoint = exitPoint;
                label = exitOpen ? "Выход из школы" : "Откройте входную дверь";
            }
            else
            {
                // Line up with the open half before moving toward the door.
                // Recover to the corridor first if close to the window piers.
                var align = local.Z <= safeLateralZ;
                label = align ? "Входная дверь" : "Отойдите от окна";
                waypoint = school.ToGlobal(align ? new Vector3(gapX, .05f, local.Z)
                    : new Vector3(local.X, .05f, corridorZ));
            }
            return true;
        }
        Vector3 destination;
        if (!schoolCopyGoal && clearingEntrance)
            destination = new(local.X, .05f, exitPorchZ);
        else if (!inside)
        {
            label = "Вход в школу";
            var side = local.X < 0f ? -1f : 1f;
            if (local.Z < -5.15f && Mathf.Abs(local.X) < 10.45f)
                destination = new(side * 10.6f, .05f, -6.1f);
            else if (Mathf.Abs(local.X) >= 9.65f && local.Z < 6.15f)
                destination = new(side * 10.6f, .05f, 6.3f);
            else if (schoolCopyGoal && local.Z >= schoolFront - frontWallThickness)
            {
                label = "Вход в школу";
                if (connectedWorld?.AddressApproachPath("ACC-ADR-SQUARE-SCHOOL") is { Count: > 0 } schoolApproach
                    && (Mathf.Abs(local.X) > 1.25f || local.Z > school.ToLocal(schoolApproach[0]).Z + .18f))
                {
                    waypoint = schoolApproach[0];
                    label = "Ступени школы";
                    return true;
                }
                destination = new(0, .05f, closedDoorStandoffZ);
                if (connectedWorld?.TryGetSchoolEntranceObjectivePoint(school, closedDoorStandoffZ,
                    corridorZ, out var entry, out var open) == true)
                {
                    var gap = school.ToLocal(entry).X;
                    var singleLeaf = open && Mathf.Abs(gap) > .1f;
                    // In front of the sweep, offer the other leaf as well.
                    // A single leaf leaves less than 4 cm beyond the capsule.
                    var enteringGap = singleLeaf && local.Z < 6.75f && Mathf.Abs(local.X - gap) < .15f;
                    if (!open || (singleLeaf && !enteringGap && local.Z > schoolFront + playerRadius))
                    {
                        var closed = singleLeaf && gap < 0f ? "SquareSchoolEntranceRUse" : "SquareSchoolEntranceLUse";
                        if (Mathf.Abs(local.X) < 1.15f && local.Z <= closedDoorStandoffZ + .35f
                            && connectedWorld.GetZoneInstance("village_day")?.GetNodeOrNull<InteractionTarget>(closed) is { } door)
                        {
                            label = open ? "Откройте вторую створку" : "Откройте дверь школы";
                            waypoint = door.GlobalPosition;
                            return true;
                        }
                    }
                    else
                    {
                        // Already passing through one side: lead forward on
                        // its free centre line, never back to the other handle.
                        if (singleLeaf) gap -= Mathf.Sign(gap) * .02f;
                        destination = new(gap, .05f, singleLeaf ? Mathf.Max(corridorZ, local.Z - .45f) : corridorZ);
                    }
                }
            }
            else if (local.Z < 6.15f)
                destination = new(local.X, .05f, 6.3f);
            else
                destination = new(0, .05f, 6.3f);
        }
        else if (local.Z < 2.82f)
        {
            if (schoolCopyGoal && local.X < -6.28f)
            {
                if (local.Z > 2.4f) destination = new(staffX, .05f, roomSideZ);
                else
                {
                    // The tea table and bookshelves leave one aisle. Both
                    // targets are in reach from its far end, beside the desk.
                    if (local.Z <= -1.5f || _player?.FocusedInteractionId == mission.InteractionId) return false;
                    label = mission.InteractionId == "urman.fullgame:interaction/pw-school-copy-source"
                        ? "Стол с альбомом" : "К учительнице";
                    destination = new(-8f, .05f, -2.25f);
                }
            }
            else
            {
                // Leave the current class/museum through its own opening, never through a partition.
                var doorX = local.X < -6.28f ? staffX : local.X < -.5f ? -2.5f : local.X < 5.2f ? 2.5f : 6.4f;
                label = doorX == staffX ? "Дверь учительской" : "Выход в коридор";
                // Aim down the aisle while approaching the door instead of
                // requesting a sideways step by the desk several metres away.
                destination = Mathf.Abs(local.X - doorX) > .1f
                    ? new(doorX, .05f, local.X < -6.28f ? roomSideZ : Mathf.Min(local.Z, roomSideZ))
                    : new(doorX, .05f, corridorZ);
            }
        }
        else if (schoolCopyGoal && local.Z > safeLateralZ)
        {
            // FrontWall's 0.35 m body ends at Z5.15; the .35 m player radius
            // needs to clear that plane before crossing the narrow window piers.
            label = "Коридор к учительской";
            destination = new(local.X, .05f, corridorZ);
        }
        else if (schoolCopyGoal && Mathf.Abs(local.X - staffX) <= .1f)
            destination = new(staffX, .05f, roomSideZ);
        else if (local.Z < corridorZ)
        {
            // The bench's near edge is Z3.61; Z4.05 leaves .09 m beyond the
            // player's .35 m radius. Stay on this X until clear of the bench.
            label = schoolCopyGoal ? "Коридор к учительской" : "Коридор к выходу";
            destination = new(local.X, .05f, corridorZ);
        }
        else if (!schoolCopyGoal && Mathf.Abs(local.X) <= .1f)
            // Clear the doorway before resuming the distant street destination.
            destination = new(0, .05f, 6.3f);
        else if (schoolCopyGoal)
        {
            label = "Дверь учительской";
            destination = new(staffX, .05f, local.Z);
        }
        else
        {
            label = "Входная дверь";
            destination = new(0, .05f, local.Z);
        }

        waypoint = school.ToGlobal(destination);
        return true;
    }

    private static bool TryGetSchoolStreetApproach(Vector3 player, out Vector3 waypoint, out string label)
    {
        waypoint = default;
        label = "Главная улица";
        var road = AgentBAct1Layout.MainRoadAxis;
        var plaza = AgentBAct1Layout.PlazaWalkAxis;
        var east = plaza[6];
        Vector2 point;
        // Approach from the house on the clear side of the parked Niva.
        // Leave the road beyond the bus shelter, then skirt the garden.
        var join = AgentBAct1Layout.HousePathAxis[0];
        if (player.X < join.X - .35f && Mathf.Abs(player.Z - join.Y) < 1.4f)
            point = join;
        else if (player.Z < road[6].Y - .35f)
            point = road[6] + Vector2.Right * .6f;
        else if (player.Z < road[5].Y - .35f && player.X > plaza[1].X)
            point = road[5] + Vector2.Right * .6f;
        else if (player.Z < east.Y - .35f && player.X >= plaza[1].X - 1f)
        {
            point = east;
            label = "Дорожка вдоль площади";
        }
        else return false;
        waypoint = new(point.X, AgentBAct1HeightField.CollisionGround(point.X, point.Y) + .05f, point.Y);
        return true;
    }

    private bool TryGetSchoolToForestStreetWaypoint(PlayerMission mission, Vector3 playerPosition,
        out Vector3 waypoint, out string label)
    {
        waypoint = default;
        label = "Главная улица";
        if (_bridge?.CurrentZoneId != "village_day" || mission.TargetZoneId != "village_day"
            || mission.InteractionId != RuntimeBridge.PhotoBookForestEntryInteractionId)
            return false;

        // The school opens onto the north side of the square. Take its
        // pedestrian path east of the garden before resuming the forest cue.
        var west = AgentBAct1Layout.PlazaWalkAxis[5];
        var east = AgentBAct1Layout.PlazaWalkAxis[6];
        var street = AgentBAct1Layout.MainRoadAxis[4];
        var position = new Vector2(playerPosition.X, playerPosition.Z);
        Vector2 point;
        if (position.X >= west.X - .5f && position.X < street.X - .9f
            && position.Y >= east.Y - 1f && position.Y <= east.Y + 6f)
        {
            point = street;
            if (position.X < east.X - .35f)
            {
                point = position.Y > east.Y + .45f
                    ? new Vector2(Mathf.Clamp(position.X, west.X, east.X), east.Y)
                    : east;
                label = "Дорожка вдоль площади";
            }
        }
        else
        {
            // Use the road bends. The bridge owns both approaches and the
            // final stretch should point at the actual three-trunk stance.
            if (Mathf.Abs(position.X) > 8f) return false;
            var road = AgentBAct1Layout.MainRoadAxis;
            var path = AgentBAct1Layout.ZiratRoadAxis;
            if (position.Y > road[5].Y + 1f) point = road[5];
            else if (position.Y > road[6].Y + 1f) point = road[6];
            else if (position.Y > road[8].Y + 1f) point = road[8];
            else if (position.Y > road[10].Y + 1f) point = road[10];
            else if (position.Y > road[^1].Y + 1f) point = road[^1];
            else if (position.Y > path[2].Y + 1f) point = path[2];
            else return false;
            label = position.Y > road[^1].Y + 1f ? "По улице Тукая" : "Мимо кладбища к мосту";
        }
        waypoint = new Vector3(point.X, AgentBAct1HeightField.CollisionGround(point.X, point.Y) + .05f, point.Y);
        return true;
    }

    private bool TryGetPublicBuildingObjectiveWaypoint(PlayerMission mission, Vector3 playerPosition,
        float playerRadius, out Vector3 waypoint, out string label)
    {
        waypoint = default;
        label = string.Empty;
        var leaving = mission.InteractionId is PhotoBankApproachPresence.EnterBankInteractionId
            or "urman.fullgame:interaction/pw-home-enter-house";
        if (_objectiveMarkerTarget is not { } target || _main.ConnectedWorld is not { } world
            || (leaving ? playerPosition.Z < AgentBAct1Layout.MainRoadAxis[3].Y || playerPosition.X < 28f
                : !IsCouncilBankNavigationTarget(target, mission)))
            return false;

        Act1ConnectedWorld.PublicBuildingRoom? council = null;
        foreach (var room in world.PublicBuildingRooms)
        {
            if (room.Id != "council") continue;
            council = room;
            break;
        }
        if (council is null || !world.IsAncestorOf(council.Building)) return false;

        var playerPlanar = new Vector2(playerPosition.X, playerPosition.Z);
        var interior = world.PublicInteriorAt(playerPosition);
        if (leaving)
        {
            if (interior == council.Id)
                return CouncilExitWaypoint(council, playerPosition, out waypoint, out label);
            return world.TryGetCouncilStreetWaypoint(council, playerPosition, leaving: true, out waypoint, out label);
        }
        if (interior != council.Id)
        {
            if (TryGetHomeWalkWaypoint(playerPosition, leaving: true, out waypoint, out label, out _))
                return true;
            var approach = new Vector2(council.Outside.X, council.Outside.Z);
            if (world.TryGetCouncilStreetWaypoint(council, playerPosition, leaving: false, out waypoint, out label))
                return true;
            var entrance = new Vector2(council.Entrance.X, council.Entrance.Z);
            var approachDistance = approach.DistanceTo(entrance);
            if (playerPlanar.DistanceTo(approach) > approachDistance)
            {
                waypoint = council.Outside;
                label = "Сельсовет";
            }
            else
            {
                waypoint = council.Entrance;
                label = "Вход в сельсовет";
            }
            return true;
        }

        if (council.SeniVolume.HasPoint(council.Metric.ToLocal(playerPosition)))
        {
            var vestibule = new Vector2(council.Vestibule.X, council.Vestibule.Z);
            var inside = new Vector2(council.Inside.X, council.Inside.Z);
            if (playerPlanar.DistanceTo(vestibule) > vestibule.DistanceTo(inside))
            {
                waypoint = council.Vestibule;
                label = "В зал";
            }
            else
            {
                waypoint = council.Inside;
                label = "Дверь в зал";
            }
            return true;
        }

        if (_objectiveMarkerTarget is InteractionTarget { PresentationEnabled: false })
        {
            var sidePartition = council.Room.GetNodeOrNull<StaticBody3D>("OfficeSidePartitionBody");
            var sideShape = sidePartition?.GetNodeOrNull<CollisionShape3D>("Contact");
            StaticBody3D? frontPier = null;
            CollisionShape3D? frontShape = null;
            var doorFrame = council.Room.GetNodeOrNull<Node3D>("CouncilOfficeFrame");
            if (doorFrame is null) return false;
            var frameRoomX = council.Room.ToLocal(doorFrame.GlobalPosition).X;
            var openingLeft = float.NegativeInfinity;
            var openingRight = float.PositiveInfinity;
            var foundLeftPier = false;
            var foundRightPier = false;
            foreach (var child in council.Room.GetChildren())
            {
                if (child is StaticBody3D body
                    && body.Name.ToString().StartsWith("OfficeFrontPier", StringComparison.Ordinal))
                {
                    var contact = body.GetNodeOrNull<CollisionShape3D>("Contact");
                    if (contact?.Shape is not BoxShape3D pierBox) return false;
                    frontPier ??= body;
                    frontShape ??= contact;
                    var pierCenterX = council.Room.ToLocal(contact.GlobalPosition).X;
                    var pierHalfWidth = pierBox.Size.X * .5f;
                    var pierLeft = pierCenterX - pierHalfWidth;
                    var pierRight = pierCenterX + pierHalfWidth;
                    if (pierRight <= frameRoomX)
                    {
                        openingLeft = Mathf.Max(openingLeft, pierRight);
                        foundLeftPier = true;
                    }
                    else if (pierLeft >= frameRoomX)
                    {
                        openingRight = Mathf.Min(openingRight, pierLeft);
                        foundRightPier = true;
                    }
                }
            }
            var desk = council.Room.GetNodeOrNull<Node3D>("CouncilDesk");
            if (sidePartition is null || sideShape is null || sideShape.Shape is not BoxShape3D sideBox
                || frontPier is null || frontShape is null || frontShape.Shape is not BoxShape3D frontBox
                || !foundLeftPier || !foundRightPier || openingLeft >= frameRoomX || openingRight <= frameRoomX
                || desk is null)
                return false;

            var sidePlayer = sideShape.ToLocal(playerPosition);
            var sideDesk = sideShape.ToLocal(desk.GlobalPosition);
            var frontPlayer = frontShape.ToLocal(playerPosition);
            var frontDesk = frontShape.ToLocal(desk.GlobalPosition);
            if (Mathf.IsZeroApprox(sideDesk.X) || Mathf.IsZeroApprox(frontDesk.Z)) return false;
            var insideOffice = sidePlayer.X * Mathf.Sign(sideDesk.X) > sideBox.Size.X * .5f
                && frontPlayer.Z * Mathf.Sign(frontDesk.Z) > frontBox.Size.Z * .5f;
            if (!insideOffice)
            {
                var officeDoor = world.GetZoneInstance("village_day")?.GetNodeOrNull<InteractionTarget>("CouncilOfficeDoorUse");
                if (officeDoor is null || !GodotObject.IsInstanceValid(officeDoor) || !officeDoor.IsInsideTree()
                    || officeDoor.IsQueuedForDeletion() || officeDoor.InteractionId != CouncilOfficeDoorInteractionId
                    || !ObjectiveMarkerTargetVisible(officeDoor))
                    return false;

                var hallSideX = -Mathf.Sign(sideDesk.X);
                var hallSideZ = -Mathf.Sign(frontDesk.Z);
                var frontEndZ = sideShape.ToLocal(frontPier.GlobalPosition).Z;
                const float routeMargin = .05f;
                var frontWallClearance = frontBox.Size.Z * .5f + playerRadius + routeMargin;
                var behindPartitionEnd = (sidePlayer.Z - frontEndZ) * hallSideZ < frontWallClearance - .02f;
                var onHallSide = sidePlayer.X * hallSideX > sideBox.Size.X * .5f;
                if (onHallSide && behindPartitionEnd)
                {
                    var detour = sideShape.ToGlobal(new Vector3(
                        hallSideX * (sideBox.Size.X * .5f + playerRadius + routeMargin), 0,
                        frontEndZ + hallSideZ * frontWallClearance));
                    var roomPoint = council.Room.ToLocal(detour);
                    roomPoint.Y = council.Room.ToLocal(council.Inside).Y;
                    waypoint = council.Room.ToGlobal(roomPoint);
                    label = "Кабинет за углом";
                    return true;
                }

                var frameInFrontWall = frontShape.ToLocal(doorFrame.GlobalPosition);
                var insideHeightInFrontWall = frontShape.ToLocal(council.Inside).Y;
                var doorwayApproach = frontShape.ToGlobal(new Vector3(frameInFrontWall.X, insideHeightInFrontWall,
                    hallSideZ * frontWallClearance));
                var safeStripLeft = openingLeft + playerRadius + routeMargin;
                var safeStripRight = openingRight - playerRadius - routeMargin;
                if (safeStripLeft >= safeStripRight) return false;
                var playerInRoom = council.Room.ToLocal(playerPosition);
                var inSafeDoorwayStrip = playerInRoom.X >= safeStripLeft && playerInRoom.X <= safeStripRight;
                var approachSideDistance = (frontPlayer.Z - hallSideZ * frontWallClearance) * hallSideZ;
                if (!inSafeDoorwayStrip || approachSideDistance > -.02f)
                {
                    waypoint = doorwayApproach;
                    label = "Кабинет";
                    return true;
                }

                waypoint = officeDoor.GlobalPosition;
                label = "Дверь в кабинет";
                return true;
            }
        }

        waypoint = target.GlobalPosition;
        label = "Схема на столе";
        return true;
    }

    private static bool CouncilExitWaypoint(Act1ConnectedWorld.PublicBuildingRoom council, Vector3 feet,
        out Vector3 waypoint, out string label)
    {
        var room = council.Room;
        var at = room.ToLocal(feet);
        var inside = room.ToLocal(council.Inside);
        var vestibule = room.ToLocal(council.Vestibule);
        // Follow the fixed apertures. A moving door handle leads into the open leaf.
        if (at.X > inside.X - .18f)
        {
            label = "Выход во двор";
            waypoint = at.X < vestibule.X - .22f
                ? room.ToGlobal(new(vestibule.X, inside.Y, inside.Z)) : council.Outside;
            return true;
        }
        var frame = room.GetNode<Node3D>("CouncilOfficeFrame").Position;
        label = "Выход из кабинета";
        if (at.X < 0 && at.Z < -.08f)
            waypoint = room.ToGlobal(new(frame.X, 0, .02f));
        else if (at.X < .36f)
            waypoint = room.ToGlobal(new(.55f, 0, Mathf.Max(.02f, at.Z)));
        else
        {
            label = "Выход в сени";
            waypoint = Mathf.Abs(at.Z - inside.Z) > .16f
                ? room.ToGlobal(new(inside.X, inside.Y, inside.Z)) : room.ToGlobal(new(vestibule.X, inside.Y, inside.Z));
        }
        return true;
    }

    private bool TryGetHomeObjectiveWaypoint(PlayerMission mission, Vector3 playerPosition,
        out Vector3 waypoint, out string label, out float? routeDistance)
    {
        waypoint = default;
        label = "Вход в дом";
        routeDistance = null;
        if (_bridge?.CurrentZoneId != "village_day" || mission.InteractionId is not
            ("urman.fullgame:interaction/pw-home-enter-house" or "urman.chapter1:interaction/arrival-enter-house"))
            return false;

        return TryGetHomeWalkWaypoint(playerPosition, leaving: false, out waypoint, out label, out routeDistance);
    }

    private HomeApproach? GetHomeApproach()
    {
        if (_main.ConnectedWorld is not { } world) return null;
        if (_homeApproach is { } cached && ReferenceEquals(cached.World, world)) return cached;

        // Read the settled gate and its actual open contact once per world.
        // WalkChain's older interior corner is now on the wrong side of the leaf.
        var core = world.GetNodeOrNull<Node3D>("Act1CoreWorldGreybox");
        var gate = core?.GetNodeOrNull<Node3D>("Act1AuthoredExteriorKitPresentation/BabaiYardAuthoredGate");
        var rear = core?.GetNodeOrNull<Node3D>("RearYardGate/RearGateLeafHinge");
        var shed = core?.GetNodeOrNull<CollisionShape3D>("BabaiStorageBarn/TimberMembers/DoorHeadContact");
        var leaf = world.GetZoneInstance("village_day")?.GetNodeOrNull<CollisionShape3D>(
            "BabaiYardSideFenceCollision/OpenStreetLeaf");
        if (gate is null || rear is null || shed is null || leaf?.Shape is not BoxShape3D box) return null;

        static Vector2 Station(Node3D node) => new(node.GlobalPosition.X, node.GlobalPosition.Z);
        var street = AgentBAct1Layout.HousePathAxis;
        return _homeApproach = new HomeApproach(world,
            [street[0], street[^2], Station(gate), .. Act1ConnectedWorld.BabaiPorchWalk.Points],
            Station(rear), Station(shed), leaf.GlobalTransform * new Aabb(-box.Size * .5f, box.Size));
    }

    private bool TryGetHomeWalkWaypoint(Vector3 playerPosition, bool leaving, out Vector3 waypoint, out string label,
        out float? routeDistance)
    {
        waypoint = default;
        label = "Калитка";
        routeDistance = null;
        if (GetHomeApproach() is not { } home) return false;
        var position = new Vector2(playerPosition.X, playerPosition.Z);
        if (HomeWalkTarget(home, position, leaving, out label, out routeDistance) is not { } point) return false;
        waypoint = new(point.X, AgentBAct1HeightField.CollisionGround(point.X, point.Y) + .05f, point.Y);
        return true;
    }

    private static Vector2? HomeWalkTarget(HomeApproach home, Vector2 position, bool leaving, out string label,
        out float? routeDistance)
    {
        routeDistance = null;
        var route = home.Walk;
        var gate = route[2];
        var door = new Vector2(BabaiRelocation.DoorX, BabaiRelocation.DoorZ);
        var offset = position - gate;
        var rear = home.RearPin;
        var rearZ = rear.Y - .67f;
        var nearRear = Mathf.Abs(position.X - rear.X) < 2f && Mathf.Abs(position.Y - rearZ) < 1.5f;
        var inside = offset.X <= 0f && (nearRear || BabaiRelocation.OutsideNewYard(position.X, position.Y) <= .001f);
        // Keep the same direction through the full jamb depth, including the
        // capsule clearance on the street side. No other fence span is an exit cue.
        var inOpening = Mathf.Abs(offset.Y) <= .72f && Mathf.Abs(offset.X) < .85f;
        label = "Калитка";
        if (leaving && !inside && !inOpening) return null;
        if (!leaving && inside && position.X >= BabaiRelocation.DoorX && position.X <= gate.X - 1f
            && Mathf.Abs(position.Y - BabaiRelocation.DoorZ) < .6f)
        {
            label = "Вход в дом";
            routeDistance = position.DistanceTo(door);
            return door;
        }

        // Once clear of the leaf and the crate, turn onto the actual step.
        // Projecting back to the service lane here sends players away from
        // the porch even though they are facing it.
        if (!leaving && inside && position.X >= route[^1].X + .48f && position.X <= gate.X - 1f
            && Mathf.Abs(position.Y - BabaiRelocation.DoorZ) < 1.8f
            && (position.X < home.OpenLeaf.Position.X - .35f || position.Y < home.OpenLeaf.Position.Z - .35f))
        {
            var step = route[^1] + new Vector2(.42f, 0f);
            label = "Вход в дом";
            routeDistance = position.DistanceTo(step) + step.DistanceTo(door);
            return step;
        }

        var road = AgentBAct1Layout.MainRoadAxis;
        if (!inside && !inOpening && position.Y < route[0].Y - 1f && Mathf.Abs(position.X) <= 8f)
        {
            // A forest return can start beyond the gorge. Bridge alignment
            // takes precedence, then keep the route between the roadside fences.
            label = "Поворот к дому";
            var path = AgentBAct1Layout.ZiratRoadAxis;
            // Aim at the next visible bend, but count down to the same turn
            // along Tukaya even as the intermediate target changes.
            ReadOnlySpan<Vector2> bends = [path[2], road[^1], road[10], road[8], route[0]];
            for (var i = 0; i < bends.Length - 1; i++)
            {
                if (position.Y >= bends[i].Y - 1f) continue;
                var metres = position.DistanceTo(bends[i]);
                for (var j = i + 1; j < bends.Length; j++) metres += bends[j - 1].DistanceTo(bends[j]);
                routeDistance = metres;
                return bends[i];
            }
            // After the last bend, follow the entire west frontage to the
            // open gate. The lantern over the side panel is over 6 m away.
            if (position.X >= route[0].X || position.X < gate.X)
            {
                routeDistance = position.DistanceTo(route[0]);
                return route[0];
            }
        }
        // The passenger steps onto the west walk. The road-centre waypoint
        // across the parked Niva would also turn the initial view away from home.
        var verge = Act1ConnectedWorld.ArrivalPaths.WestVerge.Points;
        if (!leaving && !inside && !inOpening && position.X > gate.X && position.X < route[0].X
            && position.Y <= verge[3].Y && position.Y > verge[0].Y + .35f)
        {
            label = "Калитка · Тукая, 17";
            var i = position.Y > verge[2].Y + 1f ? 2 : position.Y > verge[1].Y + 1f ? 1 : 0;
            var metres = position.DistanceTo(verge[i]);
            for (var j = i; j > 0; j--) metres += verge[j].DistanceTo(verge[j - 1]);
            routeDistance = metres + verge[0].DistanceTo(route[1]) + route[1].DistanceTo(gate);
            // Lead into the turn before the junction passes underfoot.
            var turn = Mathf.Max(0f, 1.2f - (position.Y - verge[0].Y));
            return i == 0 ? verge[0].MoveToward(route[1], turn) : verge[i];
        }
        if (!inside && !inOpening && position.Y > road[6].Y + .35f)
        {
            var east = AgentBAct1Layout.PlazaWalkAxis[6];
            if (position.Y >= east.Y - 1f && position.X < east.X - .35f)
            {
                label = "Дорожка вдоль площади";
                return east;
            }
            label = "По улице Тукая";
            return (position.Y > road[5].Y + .35f ? road[5] : road[6]) + Vector2.Right * .6f;
        }
        if (inside && !inOpening)
        {
            label = "Проход во дворе";
            if (leaving && position.X < route[^1].X - .15f && Mathf.Abs(position.Y - route[^1].Y) < 1f)
                return route[^1];

            // Same centre and turns as the physical rear-house walk. Stay
            // between the house and the barn until clear of the porch crate.
            var shed = home.ShedDoor;
            var fork = shed + new Vector2(2.46f, -3.26f);
            if (nearRear && position.X < rear.X + .5f)
            {
                label = "Задняя калитка";
                return position.X < rear.X - .35f && Mathf.Abs(position.Y - rearZ) > .2f
                    ? new Vector2(rear.X - .95f, rearZ) : new Vector2(rear.X + 1f, rearZ);
            }
            if (position.Y > fork.Y - .4f && position.X < fork.X - .2f)
            {
                if (position.Y > shed.Y - 1.25f && Mathf.Abs(position.X - shed.X) < 2.5f)
                    return new Vector2(shed.X, shed.Y - 1.49f);
                return position.X < shed.X - .25f ? new Vector2(shed.X, rearZ) : fork;
            }

            // From the well side pass the sled and round the end of the
            // open leaf before rejoining the yard side of the entrance.
            var bypassX = home.OpenLeaf.Position.X - .7f;
            if (position.Y > home.OpenLeaf.GetCenter().Z && position.X >= fork.X - .2f)
            {
                if (position.X > bypassX + .2f)
                {
                    var beyondSled = shed.Y - .38f;
                    if (position.X > gate.X - 1.05f && position.Y < beyondSled - .12f)
                        return new Vector2(position.X, beyondSled);
                    return new Vector2(bypassX, beyondSled);
                }
                return new Vector2(bypassX, fork.Y);
            }
            if (position.Y > fork.Y - .4f && position.X < bypassX + .45f)
                return Act1ConnectedWorld.BabaiPorchWalk.Points[3];

            // The cleared service gap joins the lane beside the raised bed.
            // Never route an ordinary objective through the optional drift.
            var laneX = gate.X - 1.2f;
            if (leaving && position.X > laneX - .35f && offset.Y < -.72f
                && position.Y >= BabaiRelocation.DoorZ - .65f)
            {
                // Beside the bed the entrance is visible along the fence.
                // Face the opening, with room for the post and the keeper.
                label = "Калитка";
                return new Vector2(Mathf.Min(position.X, gate.X - .68f), gate.Y);
            }
            if (position.Y < BabaiRelocation.DoorZ - .65f || (position.X > laneX - .35f && offset.Y < -.72f))
            {
                if (!leaving)
                {
                    label = "Вход в дом";
                    routeDistance = Mathf.Abs(position.X - laneX) + Mathf.Abs(position.Y - door.Y) + Mathf.Abs(laneX - door.X);
                }
                if (Mathf.Abs(position.X - laneX) > .2f) return new Vector2(laneX, position.Y);
                return new Vector2(laneX, leaving ? route[3].Y : BabaiRelocation.DoorZ);
            }
        }

        // Project only onto the player's side, except in the actual opening.
        // Both directions use one continuous walk and advance by metres, so
        // the closely spaced points at the threshold cannot send us back.
        var first = inside && !inOpening ? 2 : 0;
        var last = inside || inOpening ? route.Length - 2 : 1;
        var distance = float.PositiveInfinity;
        var closest = route[first];
        var next = first;
        for (var i = first; i <= last; i++)
        {
            var leg = route[i + 1] - route[i];
            var fraction = Mathf.Clamp((position - route[i]).Dot(leg) / leg.LengthSquared(), 0f, 1f);
            var point = route[i] + leg * fraction;
            var d = position.DistanceSquaredTo(point);
            if (d >= distance) continue;
            distance = d;
            closest = point;
            next = leaving ? i : i + 1;
        }

        if (!inside && !inOpening && distance > .25f)
        {
            label = "Калитка · Тукая, 17";
            routeDistance = position.DistanceTo(gate);
            // Recover on the street side with room to clear the fence post.
            return closest.X < gate.X + .85f ? route[1].Lerp(route[0], .15f) : closest;
        }
        if (inside && !leaving)
        {
            // The arrow looks just around the bend. Count the whole remaining
            // walk to the porch and across the landing to the door.
            label = "Вход в дом";
            var metres = position.DistanceTo(closest) + closest.DistanceTo(route[next]);
            for (var i = next + 1; i < route.Length; i++) metres += route[i - 1].DistanceTo(route[i]);
            routeDistance = metres + route[^1].DistanceTo(door);
        }
        else
        {
            label = inOpening ? "Калитка" : !inside ? "Калитка · Тукая, 17" : "Дорожка к калитке";
            if (!inside && !inOpening) routeDistance = position.DistanceTo(gate);
        }
        var ahead = .85f;
        for (; next >= 0 && next < route.Length; next += leaving ? -1 : 1)
        {
            var length = closest.DistanceTo(route[next]);
            if (length > ahead) return closest.MoveToward(route[next], ahead);
            ahead -= length;
            closest = route[next];
        }
        return leaving ? route[0] : door;
    }

    internal bool TryGetVillageMapNavigation(RuntimeBridge bridge, out Vector2 position, out Vector2 forward,
        out Vector2? objective, out string? label)
    {
        position = forward = default;
        objective = null;
        label = null;
        if (!ReferenceEquals(_bridge, bridge) || !bridge.IsPhotoWorldsCampaign
            || bridge.SessionIdentity is null || bridge.IsPhotoWorldPresentationDeferred
            || bridge.ActiveSceneId != "urman.fullgame:scene/pw-home"
            || bridge.CurrentZoneId is not ("village_day" or "house_old_pc")
            || !GodotObject.IsInstanceValid(_main) || !_main.IsInsideTree()
            || _player is not { } player || !GodotObject.IsInstanceValid(player)
            || !player.IsInsideTree() || player.IsQueuedForDeletion() || player.SessionTransitionActive
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { } camera)
            return false;

        position = new Vector2(player.GlobalPosition.X, player.GlobalPosition.Z);
        var direction = -camera.GlobalBasis.Z;
        forward = new Vector2(direction.X, direction.Z).Normalized();
        if (JournalUi.CurrentPlayerMission(bridge) is not { } mission
            || (!string.IsNullOrWhiteSpace(mission.TargetZoneId) && mission.TargetZoneId != bridge.CurrentZoneId))
            return true;

        // A map marks the authored approach stance; the world cue may point at its facing witness.
        var anchor = string.IsNullOrWhiteSpace(mission.AnchorPath) ? null : _main.GetNodeOrNull<Node3D>(mission.AnchorPath);
        var target = ObjectiveMarkerTargetAvailable(anchor, mission, endpoint: true)
            ? anchor : ResolveObjectiveMarkerTarget(mission, out _);
        if (target is null) return true;
        objective = new Vector2(target.GlobalPosition.X, target.GlobalPosition.Z);
        label = string.IsNullOrWhiteSpace(mission.TargetLabel) ? mission.Title : mission.TargetLabel;
        return true;
    }

    private Node3D? ResolveObjectiveMarkerTarget(PlayerMission mission, out bool usingAnchor)
    {
        if (mission.InteractionId == RuntimeBridge.PhotoBookForestEntryInteractionId
            && mission.TargetZoneId is "house_old_pc" or "village_day")
        {
            // Both origins use the same interaction. Resolve only the stance
            // earned by the mission, never a similarly named target elsewhere.
            var origin = mission.TargetZoneId == "house_old_pc" ? "PW_HOME_TABLE" : "PW_FOREST_ENTRY";
            usingAnchor = true;
            return _main.TryGetPhotoVisitOriginAnchor(mission.TargetZoneId, origin, out var book)
                && ObjectiveMarkerTargetAvailable(book, mission, endpoint: true) ? book : null;
        }
        if (mission.InteractionId is HousePhotoEntryInteractionId or RuntimeBridge.PhotoBookCellarEntryInteractionId)
        {
            // The entry gates use stances computed from the live façades.
            var anchorId = mission.InteractionId == HousePhotoEntryInteractionId
                ? "PW_HOME_PHOTO_ENTRY" : "PW_CELLAR_ENTRY";
            usingAnchor = true;
            return _main.TryGetPhotoVisitOriginAnchor("village_day", anchorId, out var stance)
                && ObjectiveMarkerTargetAvailable(stance, mission, endpoint: true) ? stance : null;
        }

        var anchor = string.IsNullOrWhiteSpace(mission.AnchorPath) ? null : _main.GetNodeOrNull<Node3D>(mission.AnchorPath);
        // Guide players to the stance first when an action checks their position.
        // The PC actions run in OldPcUi. Their physical destination is
        // the computer itself, with no second interaction out in the scene.
        if ((mission.BookAction == PlayerBookAction.Enter
                || mission.InteractionId == ForestReturnInteractionId || mission.Id == "world-common-note"
                || mission.InteractionId is "urman.fullgame:interaction/pw-water-encounter"
                    or "urman.fullgame:interaction/pw-water-reflection"
                || mission.InteractionId == PhotoWorldEpiloguePresence.TakeNowInteractionId
                || (mission.TargetZoneId == "house_old_pc" && anchor is not null && anchor.Name == "OldPc"))
            && ObjectiveMarkerTargetAvailable(anchor, mission, endpoint: true))
        {
            usingAnchor = true;
            return anchor;
        }

        usingAnchor = false;
        if (!string.IsNullOrWhiteSpace(mission.InteractionId))
        {
            // The HUD caches this lookup; the map resolves once when its notebook projection refreshes.
            var pending = new Stack<Node>();
            pending.Push(_main);
            while (pending.TryPop(out var node))
            {
                if (node.IsQueuedForDeletion() || (node is Node3D { Visible: false } spatial
                    && !IsActiveSuppressedObjectiveZone(spatial))) continue;
                if (node is InteractionTarget target && ObjectiveMarkerTargetAvailable(target, mission)) return target;
                foreach (var child in node.GetChildren()) pending.Push(child);
            }
        }
        if (!ObjectiveMarkerTargetAvailable(anchor, mission, endpoint: true)) return null;
        usingAnchor = true;
        return anchor;
    }

    private bool ObjectiveMarkerTargetAvailable(Node3D? target, PlayerMission mission, bool endpoint = false)
    {
        if (target is null || !GodotObject.IsInstanceValid(target) || target.IsQueuedForDeletion()
            || !target.IsInsideTree() || !ObjectiveMarkerTargetVisible(target) || !_main.IsAncestorOf(target)) return false;
        if (target is InteractionTarget { PresentationEnabled: false }
            && !IsCouncilBankNavigationTarget(target, mission)) return false;
        // The mission owns semantic unlocks; proximity/aim gates must not hide a known destination.
        return endpoint || string.IsNullOrWhiteSpace(mission.InteractionId)
            || target is InteractionTarget interaction && interaction.InteractionId == mission.InteractionId;
    }

    private bool IsCouncilBankNavigationTarget(Node3D target, PlayerMission mission)
    {
        if (target is not InteractionTarget interaction || !GodotObject.IsInstanceValid(interaction)
            || interaction.InteractionId != mission.InteractionId
            || mission.InteractionId is not (BankCopySourceInteractionId or BankCopyPermissionInteractionId)
            || !interaction.IsInsideTree() || interaction.IsQueuedForDeletion()
            || _bridge is not { } bridge || !CouncilPhotoCopyPresence.IsCouncilRoute(bridge)
            || !GodotObject.IsInstanceValid(_main) || !_main.IsInsideTree()
            || _main.ConnectedWorld is not { } world || !world.IsAncestorOf(interaction))
            return false;

        foreach (var room in world.PublicBuildingRooms)
            if (room.Id == "council" && room.Building.IsAncestorOf(interaction)) return true;
        return false;
    }

    private static bool ObjectiveMarkerTargetVisible(Node3D target)
    {
        if (!target.Visible) return false;
        for (var ancestor = target.GetParent(); ancestor is not null; ancestor = ancestor.GetParent())
        {
            if (ancestor.IsQueuedForDeletion()
                || (ancestor is Node3D { Visible: false } spatial && !IsActiveSuppressedObjectiveZone(spatial)))
                return false;
        }
        return true;
    }

    // The active legacy street hides its old visuals while retaining the real interaction owners.
    private static bool IsActiveSuppressedObjectiveZone(Node3D node) => node is StyleBenchmarkZone
        && node.GetMeta("legacyPresentationSuppressed", false).AsBool()
        && node.GetMeta("activePresentation", false).AsBool();

    private void EnsureObjectiveMarker()
    {
        if (_objectiveMarker is not null && GodotObject.IsInstanceValid(_objectiveMarker)) return;
        var layer = GetNodeOrNull<CanvasLayer>("Act1DemoRouteCue");
        if (layer is null)
        {
            layer = new CanvasLayer { Name = "Act1ObjectiveMarker", Layer = 84 };
            AddChild(layer);
        }
        _objectiveMarker = new Control { Name = "ObjectiveMarker", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        layer.AddChild(_objectiveMarker);
        _objectiveMarkerOutline = new Polygon2D { Name = "Outline" };
        _objectiveMarkerGlyph = new Polygon2D { Name = "Destination" };
        _objectiveMarkerOutline.Polygon = ObjectiveArrow;
        _objectiveMarkerGlyph.Polygon = ObjectiveArrow;
        _objectiveMarkerLabelPlate = new PanelContainer
        {
            Name = "DestinationPlate",
            ThemeTypeVariation = UrmanUiTheme.SubtitlePanel,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        if (_bearingPaper is not null) _objectiveMarkerLabelPlate.AddThemeStyleboxOverride("panel", _bearingPaper);
        _objectiveMarker.AddChild(_objectiveMarkerLabelPlate);
        _objectiveMarker.AddChild(_objectiveMarkerOutline);
        _objectiveMarker.AddChild(_objectiveMarkerGlyph);
        _objectiveMarkerInset = new MarginContainer { Name = "BearingInset", MouseFilter = Control.MouseFilterEnum.Ignore };
        _objectiveMarkerLabelPlate.AddChild(_objectiveMarkerInset);
        _objectiveMarkerLabel = new Label
        {
            Name = "DestinationLabel", HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            ThemeTypeVariation = UrmanUiTheme.Subtitle,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _objectiveMarkerInset.AddChild(_objectiveMarkerLabel);
        _objectiveMarkerSettings = null;
        _objectiveMarkerDisplayedName = null;
        _objectiveMarkerDisplayedDistance = -1;
        _objectiveMarkerDisplayedInspectionTarget = false;
        _objectiveMarkerViewportSize = new Vector2(-1, -1);
        _objectiveMarkerScale = -1;
        _objectiveMarkerGlyphRotation = float.NaN;
        _objectiveMarkerGlyphScale = -1;
    }

    private void SetObjectiveBearingGlyph(float rotation, float scale)
    {
        if (!Mathf.IsEqualApprox(_objectiveMarkerGlyphRotation, rotation))
        {
            _objectiveMarkerGlyphRotation = rotation;
            _objectiveMarkerGlyph!.Rotation = _objectiveMarkerOutline!.Rotation = rotation;
        }
        if (!Mathf.IsEqualApprox(_objectiveMarkerGlyphScale, scale))
        {
            _objectiveMarkerGlyphScale = scale;
            _objectiveMarkerGlyph!.Scale = Vector2.One * scale;
            _objectiveMarkerOutline!.Scale = Vector2.One * scale * 1.4f;
        }
    }

    private void HideObjectiveMarker(bool targetResolved = false)
    {
        _objectiveBookPrompt = false;
        _objectiveMarkerTargetResolved = targetResolved;
        _objectiveMarkerWaypointResolved = false;
        _objectiveMarkerWaypointRefresh = 0;
        if (_objectiveMarker is not null && GodotObject.IsInstanceValid(_objectiveMarker)) _objectiveMarker.Visible = false;
        if (_routeCueDestination is not null) _routeCueDestination.Visible = false;
    }
}
