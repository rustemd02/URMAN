using Godot;
using System.Text.Json.Nodes;
using Urman.Core.Persistence;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Presentation coordinator for the authored fleet. RuntimeBridge's existing
/// world.props and SaveGameV3 remain the sole persistence owner.
/// </summary>
public partial class VehicleFleet : Node3D
{
    public const string DefinitionPath="res://content/vehicles/act1_vehicles.v1.json";
    public const string FleetStateId="vehicle/fleet";
    private readonly List<VehicleController> _vehicles=new();
    private Act1ConnectedWorld _world = null!;
    private RuntimeBridge? _bridge;
    private FirstPersonController? _player;
    private PauseMenuUi? _pauseMenu;
    private SettingsUi? _settingsUi;
    private object? _session;
    private bool _dirty;
    private bool _saving;
    private bool _loading;
    private int _projectionFrames;
    private bool _sessionProjectionPending;
    private bool _exteriorGeometryEnabled;
    private bool _placementValidationDeferred=true;
    private string? _occupiedIdToRestore;
    private bool _restorePlayerHeld;
    private string? _projectionFailure;
    private Vector3? _lastStandingFeet;
    private double _commitDelay;
    private Task<bool> _pending=Task.FromResult(true);
    private Task<bool>? _flushTask;
    private float _textScale=-1;
    private double _movingHintSeconds;
    private double _hintRefresh;
    private bool _shortHint, _hintHighContrast;
    private (bool Compact, bool Moving, bool AtExitSpeed, bool Pad, VehicleController.NivaStep Step) _lastHudState;
    internal bool HasPadHelp { get; private set; }
    private float _hintWidth;
    private string? _lastHint;
    private string? _lastNotice;
    private Label _hint=null!;
    private HFlowContainer? _nivaStrip;
    private ActionPromptUi _nivaMain = null!, _nivaExtra = null!, _nivaBrakeOrExit = null!;
    private Label _nivaGuide = null!;
    private AccessibilitySettingsSnapshot? _nivaStyle;
    private CanvasLayer _hud=null!;
    private Control _streetSketch = null!;
    private SettlementMapControl? _notebookMap;
    private double _sketchDelay;

    private void DrawStreetSketch()
    {
        if (Occupied is not { } car || !IsInstanceValid(_notebookMap)) return;
        _notebookMap!.DrawDrivingSketch(_streetSketch, _session, car.GlobalPosition, -car.GlobalBasis.Z);
    }

    private void UpdateStreetSketch(double delta, bool show)
    {
        if (!show)
        {
            if (_streetSketch.Visible) _streetSketch.Hide();
            _sketchDelay = 0;
            return;
        }
        _sketchDelay -= delta;
        if (_sketchDelay > 0) return;
        _sketchDelay = .08;
        if (!IsInstanceValid(_notebookMap) || !_notebookMap!.IsInsideTree())
            _notebookMap = GetTree().GetFirstNodeInGroup("notebook_street_sketch") as SettlementMapControl;
        var viewport = GetViewport().GetVisibleRect().Size;
        var side = Mathf.Clamp(viewport.Y * .205f, 104f, 188f);
        _streetSketch.Visible = viewport.X >= 720 && viewport.Y >= 480
            && _notebookMap?.HasDrivingSketch(_session) == true;
        if (!_streetSketch.Visible) return;
        _streetSketch.Size = Vector2.One * side;
        _streetSketch.Position = new(22, viewport.Y - side - 26);
        _streetSketch.QueueRedraw();
    }

    private void BuildNivaStrip()
    {
        var strip = new HFlowContainer
        {
            Name = "NivaActions", AnchorRight = 1, AnchorTop = 1, AnchorBottom = 1,
            OffsetTop = -22, OffsetBottom = -22, OffsetRight = -24,
            GrowVertical = Control.GrowDirection.Begin, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        strip.AddThemeConstantOverride("h_separation", UrmanUiTheme.Space.S);
        strip.AddThemeConstantOverride("v_separation", UrmanUiTheme.Space.Xs);
        ActionPromptUi AddPrompt(string name)
        {
            var prompt = new ActionPromptUi
            {
                Name = name, AnchorTop = 0, AnchorBottom = 0, AnchorRight = 0, OffsetTop = 0,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            };
            strip.AddChild(prompt);
            return prompt;
        }
        _nivaMain = AddPrompt("Drive");
        _nivaExtra = AddPrompt("Engine");
        _nivaBrakeOrExit = AddPrompt("BrakeOrExit");
        _nivaGuide = new Label { Name = "Help", MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        strip.AddChild(_nivaGuide);
        _hud.AddChild(strip);
        _nivaStrip = strip;
    }

    private void ShowNivaStrip(VehicleController car, bool moving, bool pad, string approach)
    {
        if (_nivaStrip is null) BuildNivaStrip();
        _nivaStrip!.OffsetLeft = _streetSketch.Visible ? _streetSketch.Size.X + 32f : 24f;
        _nivaStrip.Show();
        var settings = _player!.Accessibility;
        if (!Equals(_nivaStyle, settings))
        {
            _nivaStyle = settings;
            _nivaMain.ApplySettings(settings);
            _nivaExtra.ApplySettings(settings);
            _nivaBrakeOrExit.ApplySettings(settings);
            UrmanUiTheme.ApplyWorldText(_nivaGuide, settings, UrmanUiTheme.Size.Button);
        }
        string H(string action) => InputBindingService.ActionHint(action, pad);
        // Keep speed and the radio legible through a brief stop. The door
        // follows the real exit threshold, independently of that grace period.
        if (moving) _nivaMain.Present("", approach + car.NivaSpeedReadout(), ActionPromptUi.Symbol.None);
        else if (car.EngineRunning) _nivaExtra.Present(H("carry_use"), "Заглушить", ActionPromptUi.Symbol.Ignition);
        else _nivaExtra.Hide();
        var step = moving ? _nivaExtra : _nivaMain;
        switch (car.NextNivaStep)
        {
            case VehicleController.NivaStep.Start:
                step.Present(H("carry_use"), "Завести", ActionPromptUi.Symbol.Ignition);
                break;
            case VehicleController.NivaStep.Starting:
                step.Present("", "Запуск двигателя…", ActionPromptUi.Symbol.Ignition);
                break;
            case VehicleController.NivaStep.ReleaseBrake:
                step.Present(H("crouch"), "Снять с ручника", ActionPromptUi.Symbol.ParkingBrake);
                break;
            case VehicleController.NivaStep.Drive when !moving:
                var forward = H("move_forward").Trim('[', ']');
                var back = H("move_backward").Trim('[', ']');
                var keys = forward == "Левый стик ↑" && back == "Левый стик ↓"
                    ? "Левый стик ↑↓" : $"{forward} / {back}";
                step.Present(keys, "Вперёд / назад", ActionPromptUi.Symbol.Steering);
                break;
            default:
                step.Hide();
                break;
        }
        if (car.AtExitSpeed) _nivaBrakeOrExit.Present(H("interact"), "Выйти", ActionPromptUi.Symbol.Door);
        else _nivaBrakeOrExit.Present(H("jump"), "Тормоз", ActionPromptUi.Symbol.Brake);
        _nivaGuide.Text = car.NivaHelpHint(pad);
        _nivaGuide.Visible = _nivaGuide.Text.Length != 0;
    }

    private void ShowVehicleHint(string text, bool compact)
    {
        var settings = _player!.Accessibility;
        var scale = (float)settings.TextScale;
        var inset = _streetSketch.Visible ? _streetSketch.Size.X + 32f : 24f;
        var width = GetViewport().GetVisibleRect().Size.X - inset - 24f;
        var styleChanged = compact != _shortHint || _hintHighContrast != settings.HighContrast
            || !Mathf.IsEqualApprox(scale, _textScale);
        if (!styleChanged && text == _lastHint && Mathf.IsEqualApprox(_hintWidth, width)) return;
        if (styleChanged)
        {
            _shortHint = compact;
            _hintHighContrast = settings.HighContrast;
            _textScale = scale;
            UrmanUiTheme.ApplyWorldText(_hint, settings,
                compact ? UrmanUiTheme.Size.WorldPrompt : UrmanUiTheme.Size.Button);
            if (compact)
                _hint.AddThemeStyleboxOverride("normal", UrmanUiTheme.PlateBox(UrmanUiTheme.Colours(settings).Ink));
            else
                _hint.RemoveThemeStyleboxOverride("normal");
            _hint.VerticalAlignment = compact ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        }
        _hintWidth = width;
        if (text != _lastHint) _hint.Text = _lastHint = text;
        // Size the backing to the actual bound keys. Longer assignments or
        // large print can wrap upward without covering the driving sketch.
        var gutter = 0f;
        if (compact && !text.Contains('\n'))
        {
            var line = _hint.GetThemeFont("font").GetStringSize(text, fontSize: _hint.GetThemeFontSize("font_size"));
            gutter = Mathf.Max(0, Mathf.Floor((width - line.X - UrmanUiTheme.Space.L * 2) * .5f));
        }
        _hint.OffsetLeft = inset + gutter;
        _hint.OffsetRight = -24f - gutter;
        _hint.OffsetTop = compact ? _hint.OffsetBottom - 52f * scale : -165f * scale;
    }
    public IReadOnlyList<VehicleController> Vehicles=>_vehicles;
    internal Vector3? ParkedNivaForNotebook(object? session)
    {
        if (session is null || !ReferenceEquals(session, _session) || !ReferenceEquals(session, _bridge?.SessionIdentity)
            || !IsExterior || !_exteriorGeometryEnabled || _sessionProjectionPending || _placementValidationDeferred
            || _projectionFailure is not null || Occupied is not null) return null;
        foreach (var car in _vehicles)
            if (car.Definition.Id == "babay-niva" && car.PlacementAvailable && car.ParkingBrake
                && car.TotalTravelMetres > 0f && car.IsInsideTree())
                return car.GlobalPosition;
        return null;
    }
    // Same first-match order as _vehicles.FirstOrDefault(vehicle=>vehicle.Driver is not null),
    // without the LINQ enumerator allocation on every HUD read.
    public VehicleController? Occupied
    {
        get
        {
            foreach(var vehicle in _vehicles)if(vehicle.Driver is not null)return vehicle;
            return null;
        }
    }
    public bool Suspended { get; private set; }
    internal bool HoldingSavePose { get; private set; }
    public string? ProjectionFailure=>_projectionFailure;
    public bool PlacementValidationDeferred=>_placementValidationDeferred;

    public void Configure(Act1ConnectedWorld world){_world=world;Name="VillageVehicles";}

    /// <summary>The connected world calls this after changing its actual collision presentation.</summary>
    public void SetZonePresentation(string zoneId,bool exteriorEnabled)
    {
        if(_exteriorGeometryEnabled==exteriorEnabled)return;
        _exteriorGeometryEnabled=exteriorEnabled;
        _placementValidationDeferred=true;
        foreach(var vehicle in _vehicles)
        { vehicle.SetPlacementAvailability(false);vehicle.Radio?.SetPaused(true); }
        // Keep the live parking, power and radio state. A zone change is not a
        // saved-session projection and must never reset a vehicle to its snapshot.
        if(exteriorEnabled)
        {
            if(_session is not null&&_projectionFailure is null)_projectionFrames=2;
        }
        else if(!_sessionProjectionPending)_projectionFrames=0;
        SetMeta("placementPresentationZone",zoneId);
    }

    internal IEnumerable<Action> PrepareVehicleJobs()
    {
        foreach (var definition in VehicleDefinition.Load(DefinitionPath))
        {
            if (definition.Kind == VehicleKind.Niva)
            {
                VehicleController? vehicle = null;
                yield return () => Act1ConnectedWorld.ProfileWorldBuildStep("vehicle-" + definition.Id + "-allocate", () =>
                {
                    // Keep the controller detached until every build step and
                    // its authored grounding have completed.
                    vehicle = new VehicleController();
                    _vehicles.Add(vehicle);
                });
                foreach (var stage in (vehicle ?? throw new InvalidOperationException("Niva controller was not allocated."))
                    .ConfigureJobs(this, definition))
                    yield return () => Act1ConnectedWorld.ProfileWorldBuildStep(
                        "vehicle-" + definition.Id + "-" + stage.Name, stage.Build);
                yield return () => Act1ConnectedWorld.ProfileWorldBuildStep("vehicle-" + definition.Id + "-ground", () =>
                    vehicle!.GroundAuthoredSpawn(point => AgentBAct1HeightField.CollisionGround(point.X, point.Z)));
            }
            else
            {
                yield return () => Act1ConnectedWorld.ProfileWorldBuildStep("vehicle-" + definition.Id, () =>
                {
                    // Configure and ground each controller before its first tree
                    // entry. The same wheels and hooves drive restore validation.
                    var vehicle = new VehicleController();
                    _vehicles.Add(vehicle);
                    vehicle.Configure(this, definition);
                    vehicle.GroundAuthoredSpawn(point => AgentBAct1HeightField.CollisionGround(point.X, point.Z));
                });
            }
        }
    }

    public override void _Ready()
    {
        AddToGroup("vehicle_fleet");
        _hud=new CanvasLayer{Name="VehicleHud",Layer=14};AddChild(_hud);
        _streetSketch = new Control { Name="DrivingSketch", Visible=false, MouseFilter=Control.MouseFilterEnum.Ignore };
        _streetSketch.Draw += DrawStreetSketch;
        _hud.AddChild(_streetSketch);
        _hint=new Label{Name="VehicleControls",HorizontalAlignment=HorizontalAlignment.Center,
            GrowVertical=Control.GrowDirection.Begin,
            VerticalAlignment=VerticalAlignment.Bottom,MouseFilter=Control.MouseFilterEnum.Ignore,
            AutowrapMode=TextServer.AutowrapMode.WordSmart};
        _hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        _hint.OffsetLeft=24;_hint.OffsetRight=-24;_hint.OffsetTop=-160;_hint.OffsetBottom=-22;
        _hud.AddChild(_hint);_hud.Visible=false;
        if (_vehicles.Count == 0)
            foreach (var job in PrepareVehicleJobs()) job();
        foreach (var vehicle in _vehicles) AddChild(vehicle);
        AttachBridge();
    }

    private void AttachBridge()
    {
        if(_bridge is not null&&GodotObject.IsInstanceValid(_bridge))return;
        _bridge=GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        if(_bridge is not null)_bridge.PlayTimeBoundary+=OnBoundary;
    }

    private void OnBoundary(string kind)
    {if(kind=="load-start")_loading=true;else if(kind is "load-restored" or "load-failed")_loading=false;}

    // View is idle after the prologue. A remap can share its button with
    // another action, in which case keep the automatic guide at stops.
    private static bool HasFreePadHelpButton()
    {
        var button = InputMap.ActionGetEvents("skip_prologue").OfType<InputEventJoypadButton>().FirstOrDefault();
        return button is not null && !InputBindingService.RemappableActions.Any(action =>
            action != "skip_prologue" && button.IsAction(action, exactMatch: true));
    }

    public override void _PhysicsProcess(double delta)
    {
        AttachBridge();
        // Cached tree lookups: each of these groups holds one authored node, so
        // a valid node still inside the tree is what GetFirstNodeInGroup would
        // return. The player body is rebuilt with the world on a session change,
        // so validity and tree membership are rechecked every tick.
        if(_player is null||!GodotObject.IsInstanceValid(_player)||!_player.IsInsideTree())
            _player=GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        if(_pauseMenu is null||!GodotObject.IsInstanceValid(_pauseMenu)||!_pauseMenu.IsInsideTree())
            _pauseMenu=GetTree().GetFirstNodeInGroup("pause_menu") as PauseMenuUi;
        if(_settingsUi is null||!GodotObject.IsInstanceValid(_settingsUi)||!_settingsUi.IsInsideTree())
            _settingsUi=GetTree().GetFirstNodeInGroup("settings_ui") as SettingsUi;
        if(_bridge?.ProjectionSessionIdentity is {} session&&!ReferenceEquals(_session,session))
            ProjectSession(session);
        else if(_projectionFrames>0&&--_projectionFrames==0)
            FinishSessionProjection();
        // GetNodesInGroup allocated a native Array<Node> plus a LINQ iterator on
        // every physics tick. One MainMenuUi is authored and Dismiss() queue-frees
        // it, so an empty group or a live un-dismissed first node already decides
        // this. The full enumeration remains as the fallback for the frame where
        // a dismissed node is still in the tree or a non-menu node shares the
        // group, preserving "at least one un-dismissed MainMenuUi".
        var menu=MainMenuUi.AnyUndismissed(GetTree());
        var demo=_bridge?.GetParent()?.GetParent() as Act1DemoRoot;
        var paused=_loading||_projectionFrames>0||_projectionFailure is not null||menu||demo?.DemoEnded==true
            ||_pauseMenu is {IsOpen:true}
            ||_settingsUi is {IsOpen:true};
        HoldingSavePose=_saving&&!paused;
        Suspended=_saving||paused;
        var vehicle=Occupied;
        var hudVisible=!paused&&vehicle is not null&&_player?.ModalOpen==false;
        if (_hud.Visible != hudVisible)
        {
            _hud.Visible = hudVisible;
            if (hudVisible) HasPadHelp = vehicle!.Definition.Kind == VehicleKind.Niva && HasFreePadHelpButton();
        }
        if(_hud.Visible)
        {
            // Hold the speed strip briefly through parking manoeuvres.
            if(!vehicle!.AtExitSpeed)_movingHintSeconds=1.2;
            else _movingHintSeconds=Math.Max(0,_movingHintSeconds-delta);
            var niva = vehicle.Definition.Kind == VehicleKind.Niva;
            var pad = _player!.CurrentInputDevice == "gamepad";
            var help = niva && (Input.IsPhysicalKeyPressed(Key.F1)
                || pad && HasPadHelp && Input.IsActionPressed("skip_prologue"));
            var moving = niva && _movingHintSeconds > 0 && !help;
            var notice = vehicle.ReleaseHint ?? vehicle.CurrentNotice;
            var compact = niva && (notice is not null || !help && (moving || !pad || HasPadHelp));
            // Stopping to check a junction is when the map is most useful.
            UpdateStreetSketch(delta, niva && !help);
            _hintRefresh-=delta;
            var state = (compact, moving, vehicle.AtExitSpeed, pad, vehicle.NextNivaStep);
            if (_hintRefresh <= 0 || state != _lastHudState || notice != _lastNotice)
            {
                _lastHudState = state;
                _lastNotice=notice;
                _hintRefresh=.10;
                // The first held press belongs to entry or to the closing menu.
                // Wait quietly for a tap, then let the existing release notice
                // name the actual control if the driver keeps holding it.
                var blocked = niva && vehicle.NextNivaStep == VehicleController.NivaStep.ReleaseControls;
                var strip = compact && notice is null && !blocked;
                if (!strip) _nivaStrip?.Hide();
                _hint.Visible = notice is not null || !compact && !blocked;
                var warning = string.Empty;
                if(moving && notice is null && vehicle.Velocity.Z < -.5f)
                {
                    // Use actual closing speed so driving along the boundary stays quiet.
                    var inForest=_bridge?.CurrentZoneId=="kara_urman_night";
                    var remaining=vehicle.GlobalPosition.Z-(inForest?ForestTrailZ:ForestApproachZ);
                    var approach=-vehicle.Velocity.Z;
                    var preview=Math.Clamp(approach*1.5f+approach*approach/8f,10f,65f);
                    if(remaining>0 && remaining<=preview)
                        warning=(inForest?"Впереди тропа. Дальше пешком.":"Лесная дорога. Остановитесь у указателя.")+"\n";
                }
                if (strip) ShowNivaStrip(vehicle, moving, pad, warning);
                else if (_hint.Visible) ShowVehicleHint(notice ?? vehicle.ControlHint(), compact);
            }
        }
        else
        {
            _movingHintSeconds=_hintRefresh=0;
            UpdateStreetSketch(delta, false);
        }
        if(Suspended)return;
        _commitDelay+=delta;
        if(_dirty&&_pending.IsCompleted&&_commitDelay>=2)
        { _commitDelay=0;_dirty=false;_pending=CommitAsync(); }
    }

    private void ProjectSession(object session)
    {
        if(_restorePlayerHeld&&_player is not null)_player.SetVehicleControl(false);
        _projectionFailure=null;_restorePlayerHeld=false;
        _sessionProjectionPending=true;_placementValidationDeferred=true;
        foreach(var vehicle in _vehicles)
        {
            // A loaded session can reuse this fleet at exactly the same parking spot.
            if (_session is not null && !ReferenceEquals(_session, session) && vehicle.Definition.Kind == VehicleKind.Niva)
                vehicle.GetNodeOrNull<VehicleSnowTracks>("VehicleVisual/VehicleSnowTracks")?.ResetForSession();
            vehicle.Radio?.SetPaused(true);
            vehicle.ResetAuthored();
        }
        _session=session;_dirty=false;_commitDelay=0;_pending=Task.FromResult(true);
        IceSurfaces.Clear();
        var props=_bridge!.SelectWorldProps();
        foreach(var vehicle in _vehicles)
            if(props.TryGetProperty(vehicle.Definition.StateId,out var record)&&!vehicle.Restore(record))
                GD.PushWarning("Invalid saved vehicle pose ignored for "+vehicle.Definition.Id+"; authored parking retained.");
        _occupiedIdToRestore=null;
        if(props.TryGetProperty(FleetStateId,out var fleet) && fleet.ValueKind == System.Text.Json.JsonValueKind.Object
            &&fleet.TryGetProperty("occupiedId",out var occupied)&&occupied.ValueKind==System.Text.Json.JsonValueKind.String)
            _occupiedIdToRestore=occupied.GetString();
        if(_exteriorGeometryEnabled&&_occupiedIdToRestore is not null&&_player is not null)
        {
            // The portable save contains seated feet. Disable the pedestrian
            // capsule before allowing any physics frame at that temporary pose.
            _player.SetVehicleControl(true);_restorePlayerHeld=true;
        }
        // All saved transforms are applied before querying any of them. Waiting
        // for physics avoids testing against the previous session's body poses.
        _projectionFrames=2;
        // Re-projecting does not create a new runtime effect or duplicate any object.
        _dirty=false;
    }

    private void FinishSessionProjection()
    {
        if(!_exteriorGeometryEnabled)
        {
            // Exterior terrain is intentionally absent from the physics space
            // indoors. No support query or fallback parking is meaningful here.
            _placementValidationDeferred=true;
            if(_occupiedIdToRestore is not null)
            {
                _projectionFailure="An occupied vehicle cannot be restored while exterior collision geometry is disabled.";
                GD.PushError(_projectionFailure);
            }
            _occupiedIdToRestore=null;
            if(_sessionProjectionPending)_dirty=false;
            _sessionProjectionPending=false;
            return;
        }
        foreach(var vehicle in _vehicles)
        {
            if(vehicle.ValidatePhysicalPlacement(out var reason))
            { vehicle.SetPlacementAvailability(true);continue; }
            vehicle.SetMeta("rejectedPlacementProbe",vehicle.DescribePlacementProbe(vehicle.GlobalTransform).ToJsonString());
            var recovered=vehicle.TryRestoreAuthoredParking();
            vehicle.SetMeta("rejectedSavedPlacement",reason);
            vehicle.SetMeta("restoredParkingRecovery",recovered);
            vehicle.SetPlacementAvailability(recovered,reason);
            if(recovered&&!_sessionProjectionPending)MarkDirty();
            GD.PushWarning("Vehicle "+vehicle.Definition.Id+" placement rejected: "+reason
                +(recovered?"; recovered to physically checked parking.":"; no clear authored parking was found."));
        }
        _placementValidationDeferred=false;
        if(_player is not null&&_occupiedIdToRestore is {} id)
        {
            var requested=_vehicles.FirstOrDefault(vehicle=>vehicle.Definition.Id==id);
            var entered=requested is {PlacementAvailable:true}&&requested.Enter(_player,restore:true);
            if(!entered&&_restorePlayerHeld)
            {
                if(TryFindRecoveryStanding(_player,requested?.GlobalPosition??_player.GlobalPosition,out var feet))
                {
                    _player.ApplyZoneSpawn(feet,_player.RotationDegrees.Y);
                    _player.SetVehicleControl(false);_lastStandingFeet=feet;
                    _player.NotifyTraversal("Транспорт зажат. Вы стоите рядом в свободном месте.");
                }
                else
                {
                    // The save owner must reject and roll back this projection.
                    // Never turn collision back on inside the rejected chassis.
                    _projectionFailure="The saved vehicle and all checked standing recovery positions are blocked.";
                    GD.PushError(_projectionFailure);
                }
            }
        }
        if(_projectionFailure is null)_restorePlayerHeld=false;
        _occupiedIdToRestore=null;
        if(_sessionProjectionPending)_dirty=false;
        _sessionProjectionPending=false;
    }

    /// <summary>Await from the existing save owner after applying its portable transform.</summary>
    public async Task<bool> CompleteLoadedProjectionAsync()
    {
        if(_bridge?.ProjectionSessionIdentity is not {} session)return false;
        _player=GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        try
        {
            if(!ReferenceEquals(_session,session))ProjectSession(session);
            while(_projectionFrames>0&&ReferenceEquals(session,_bridge.ProjectionSessionIdentity))
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            return ReferenceEquals(session,_bridge.ProjectionSessionIdentity)&&_projectionFailure is null;
        }
        finally
        {
            // The save owner's awaiting continuation rolls back a false result
            // before the next physics frame. Never leak a projection-only hold
            // into a later new game, failed read, or independent load request.
            if(ReferenceEquals(_session,session)&&_restorePlayerHeld&&Occupied is null&&_player is not null)
            { _player.SetVehicleControl(false);_restorePlayerHeld=false; }
        }
    }

    internal bool TryFindRecoveryStanding(FirstPersonController player,Vector3 anchor,out Vector3 feet)
    {
        feet=default;
        foreach(var candidate in RecoveryStandingCandidates(anchor,_bridge?.CurrentZoneId))
            if(TryResolveRecoveryStandingCandidate(player,candidate,out feet))return true;
        return false;
    }

    // Shared diagnostic enumeration: tests place real obstacles at these same
    // authored candidates. This does not override a query or force an outcome.
    internal IReadOnlyList<Vector3> RecoveryStandingCandidates(Vector3 anchor,string? zone)
    {
        var candidates=new List<Vector3>();
        var anchors=new List<Vector3>{anchor};
        if(_lastStandingFeet is {} previous)anchors.Add(previous);
        if(zone is not null&&(_world.TryGetWorldSpawn(zone,"entry",out var entry)
            ||_world.TryGetWorldSpawn(zone,"default",out entry)))anchors.Add(entry.Position);
        foreach(var centre in anchors)
        foreach(var radius in new[]{0f,1f,1.5f,2f,3f,4f,6f,8f,12f,16f})
        for(var direction=0;direction<(radius==0?1:16);direction++)
        {
            var angle=direction*Mathf.Tau/16;
            var candidate=centre+new Vector3(Mathf.Sin(angle)*radius,0,Mathf.Cos(angle)*radius);
            // The shared Foot graph answers geometry, not story permission.
            // Recovery must stay on the already available side of the forest
            // approach, and must not advance beyond the vehicle stopping point.
            if(candidate.Z < ForestTrailZ||(candidate.Z < ForestApproachZ&&zone!="kara_urman_night"))continue;
            candidate.Y=AgentBAct1HeightField.CollisionGround(candidate.X,candidate.Z);
            if(!IsWithinTerrain(candidate))continue;
            if(!candidates.Any(existing=>existing.DistanceSquaredTo(candidate)<.0001f))candidates.Add(candidate);
        }
        return candidates;
    }

    internal bool TryResolveRecoveryStandingCandidate(FirstPersonController player,Vector3 candidate,out Vector3 feet)
    {
        feet=default;
        using var ray=PhysicsRayQueryParameters3D.Create(candidate+Vector3.Up*1.5f,candidate-Vector3.Up*.8f,3);
        var recoveryExclude=new global::Godot.Collections.Array<Rid>{player.GetRid()};
        using var recoveryExcludeOwner=(global::Godot.Collections.Array)recoveryExclude;
        ray.Exclude=recoveryExclude;
        using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
        if(hit.Count==0||hit["normal"].AsVector3().Y<.82f)return false;
        candidate=hit["position"].AsVector3()+Vector3.Up*.035f;
        // Do not recover onto the roof of the blocked vehicle or fixture.
        if(Math.Abs(candidate.Y-AgentBAct1HeightField.CollisionGround(candidate.X,candidate.Z))>.45f)return false;
        if(!_world.CanVehicleTraverse(candidate,candidate,SettlementTravelMode.Foot,out _)
            ||!player.CanStandAt(candidate))return false;
        feet=candidate;return true;
    }

    private bool IsExterior=>_bridge?.CurrentZoneId is "village_day" or "zirat_road" or "kara_urman_night";

    internal bool WithinEntryReach(VehicleController vehicle) =>
        IsInstanceValid(_player) && _player!.GlobalPosition.DistanceSquaredTo(vehicle.EntryTarget.GlobalPosition) <= 2.8f * 2.8f;

    public bool TryEnter(VehicleController vehicle)
    {
        if(_player is null||_bridge?.SessionIdentity is null||Suspended||!IsExterior||!_exteriorGeometryEnabled
            ||_projectionFrames>0||_placementValidationDeferred||Occupied is not null)return false;
        if(!_vehicles.Contains(vehicle)||!WithinEntryReach(vehicle))return false;
        if(!vehicle.PlacementAvailable)
        {
            // A later removal of the actual obstruction can make the same saved
            // vehicle usable again; no item, progress or power state is recreated.
            if(!vehicle.ValidatePhysicalPlacement(out var reason))
            { _player.NotifyTraversal("Транспорт зажат. Сейчас сесть в него нельзя.");return false; }
            vehicle.SetPlacementAvailability(true);
        }
        if(_player.CanStandAt(_player.GlobalPosition))_lastStandingFeet=_player.GlobalPosition;
        return vehicle.Enter(_player);
    }

    private const float ForestApproachZ=-91.5f, ForestTrailZ=-118.5f;

    public VehicleTravelDecision EvaluateTravel(VehicleController vehicle,Vector3 from,Vector3 to)
    {
        if(!IsWithinTerrain(to))return new(false,"Здесь нет проезда.");
        // Existing scene transitions stay explicit. Driving never dispatches a quest,
        // unlocks a gate, discovers a clue, or silently switches the active chapter.
        if(to.Z < ForestApproachZ && to.Z < from.Z && _bridge?.CurrentZoneId!="kara_urman_night")
            return new(false,"Дальше лесная дорога. Остановитесь у указателя и осмотрите путь.");
        if(to.Z < ForestTrailZ && to.Z < from.Z)
            return new(false,vehicle.Definition.Kind==VehicleKind.HorseCart
                ?"Лошадь дальше не идёт. Здесь можно развернуться или сойти."
                :"Дальше узкая тропа. Здесь можно оставить транспорт.");
        var mode=vehicle.Definition.Kind switch {VehicleKind.Niva=>SettlementTravelMode.Car,
            VehicleKind.Motorcycle=>SettlementTravelMode.Motorcycle,_=>SettlementTravelMode.HorseCart};
        if(!_world.CanVehicleTraverse(from,to,mode,out var reason))return new(false,reason);
        return new(true,string.Empty,to.Z < -89? .72f:1f);
    }

    public HorseDisposition HorseMoodAt(Vector3 position)
    {
        if(_bridge?.CurrentZoneId!="kara_urman_night")return HorseDisposition.Calm;
        return position.Z < -116 ? HorseDisposition.Refusing : position.Z < -110 ? HorseDisposition.Slowing
            : position.Z < -98 ? HorseDisposition.Wary : HorseDisposition.Calm;
    }

    /// <summary>
    /// Surface family for the Niva tyre model: the packed/cleared carriageway is
    /// Road, open snow off it is Snow (the car's shoulder and yard envelope from
    /// the 2026-10-05 decision is open snow, not packed road), and a cached
    /// ice/water surface that touches the ground at the sample is Ice. Pure
    /// query; no save, zone or story state is involved.
    /// </summary>
    public VehicleSurfaceKind SurfaceAt(Vector3 position, Vector3 forward)
    {
        if (IceSurfaces.Contains(this, position)) return VehicleSurfaceKind.Ice;
        if (_world is null || _world.OnParkingSurface(position)) return VehicleSurfaceKind.Road;
        var direction = new Vector3(forward.X, 0f, forward.Z);
        if (direction.LengthSquared() < .0001f) direction = new Vector3(0, 0, -1);
        var probe = position + direction.Normalized() * .75f;
        return _world.OnVehicleCarriageway(position, probe, SettlementTravelMode.Car)
            ? VehicleSurfaceKind.Road : VehicleSurfaceKind.Snow;
    }

    internal VehicleSurfaceKind TyreSurfaceAt(Vector3 hub)
    {
        if (IceSurfaces.Contains(this, hub)) return VehicleSurfaceKind.Ice;
        if (_world is null || _world.OnParkingSurface(hub)) return VehicleSurfaceKind.Road;
        // The hub already includes the lateral offset. Applying the whole car's
        // .92 m traversal radius here would count its half-width a second time.
        var road = _world.AddressRegistry?.Graph.Nearest(Act1ConnectedWorld.AddressPoint(hub),
            mode: SettlementTravelMode.Car);
        return road is { } hit && hit.Distance <= hit.Edge.Width * .5 + .10
            ? VehicleSurfaceKind.Road : VehicleSurfaceKind.Snow;
    }

    // Ice and open water meshes already carry PainterlyMaterialLibrary's
    // "snowTrampleBlocked" material meta (the same contract the snow-rut lane
    // reads). They never move, so their world AABBs are cached once per
    // session; visibility is rechecked per candidate to respect zone
    // presentation. Frozen puddles are the one low-friction surface a vehicle
    // can actually reach, since the gorge/ravine water graph rejects driving.
    internal IceSurfaceIndex IceSurfaces { get; } = new();

    internal sealed class IceSurfaceIndex
    {
        private readonly List<(MeshInstance3D Owner, Aabb Bounds, bool ArraySurface)> _entries = new();
        private static readonly StringName Blocked = new("snowTrampleBlocked");
        private bool _bound;

        internal void Clear()
        {
            _bound = false;
            _entries.Clear();
        }

        internal bool Contains(Node owner, Vector3 position, bool rut = false)
        {
            if (!_bound)
            {
                _entries.Clear();
                Collect(owner.GetTree().Root);
                _bound = true;
            }
            // Only grip has a 96-surface cap. Ruts exclude every marked ArrayMesh.
            var count = rut ? _entries.Count : Math.Min(96, _entries.Count);
            for (var i = 0; i < count; i++)
            {
                var (mesh, box, arraySurface) = _entries[i];
                if (rut && !arraySurface) continue;
                if (position.X < box.Position.X || position.X > box.End.X
                    || position.Z < box.Position.Z || position.Z > box.End.Z) continue;
                if (!GodotObject.IsInstanceValid(mesh)) { _bound = false; continue; }
                if (!mesh.IsVisibleInTree()) continue;
                // The wheel stamp already sampled terrain at both endpoints.
                var support = rut ? position.Y : AgentBAct1HeightField.CollisionGround(position.X, position.Z);
                if (box.End.Y >= support - .03f && box.Position.Y < support + .4f) return true;
            }
            return false;
        }

        // Preserve depth-first order without allocating an iterator for every node.
        private void Collect(Node node)
        {
            var count = node.GetChildCount();
            for (var i = 0; i < count; i++)
            {
                var child = node.GetChild(i);
                if (child is MeshInstance3D mesh && mesh.IsVisibleInTree() && mesh.Mesh is { } geometry)
                {
                    var surfaces = geometry.GetSurfaceCount();
                    for (var j = 0; j < surfaces; j++)
                    {
                        if (mesh.GetActiveMaterial(j)?.GetMeta(Blocked, false).AsBool() != true) continue;
                        _entries.Add((mesh, mesh.GlobalTransform * mesh.GetAabb(), geometry is ArrayMesh));
                        break;
                    }
                }
                Collect(child);
            }
        }
    }

    public bool IsWithinTerrain(Vector3 position)=>float.IsFinite(position.X)&&float.IsFinite(position.Y)&&float.IsFinite(position.Z)
        &&position.X>AgentBAct1HeightField.MinX+3&&position.X<AgentBAct1HeightField.MaxX-3
        &&position.Z>AgentBAct1HeightField.MinZ+3&&position.Z<AgentBAct1HeightField.MaxZ-3
        &&Math.Abs(position.Y-AgentBAct1HeightField.CollisionGround(position.X,position.Z))<2.5f;

    public void MarkDirty()=>_dirty=true;

    private JsonArray Capture()
    {
        var records=new JsonArray();
        foreach(var vehicle in _vehicles)records.Add(vehicle.Capture());
        records.Add(new JsonObject{["propId"]=FleetStateId,["version"]=1,["occupiedId"]=Occupied?.Definition.Id});
        return records;
    }

    private async Task<bool> CommitAsync(bool skipUnchanged = false)
    {
        var bridge=_bridge;var session=bridge?.SessionIdentity;if(bridge is null||session is null)return false;
        try
        {
            var records=Capture();
            var result=skipUnchanged ? await bridge.FlushWorldPropsAsync(records)
                : await bridge.DispatchWorldPropsAsync(records);
            return result&&ReferenceEquals(session,bridge.SessionIdentity);
        }
        catch(Exception exception)
        {
            if(ReferenceEquals(session,bridge.SessionIdentity))GD.PushError("Vehicle state commit failed: "+exception.Message);
            return false;
        }
    }

    /// <summary>Call from RuntimeBridge.SaveSlotAsync before capturing its one snapshot.</summary>
    public Task<bool> FlushForSaveAsync()
    {
        if(_flushTask is {IsCompleted:false})return _flushTask;
        return _flushTask=FlushForSaveInnerAsync();
    }

    private async Task<bool> FlushForSaveInnerAsync()
    {
        if(_bridge?.SessionIdentity is not {} session)return true;
        _saving=true;
        try
        {
            if(!ReferenceEquals(session,_session))
            {
                _player=GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
                ProjectSession(session);
            }
            while(_projectionFrames>0&&ReferenceEquals(session,_bridge.SessionIdentity))
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            // Serialize with the periodic write, but don't let a failed write
            // veto every future save while parked. Always retry a failed write.
            // After success we can compare a fresh capture to the live state.
            var previousSucceeded=await _pending;
            if(!ReferenceEquals(session,_bridge.SessionIdentity)||!ReferenceEquals(session,_session)
                ||_projectionFailure is not null||_projectionFrames>0)return false;
            // Clear before capture so a later MarkDirty survives the await.
            _dirty=false;
            var fresh=CommitAsync(skipUnchanged:previousSucceeded);
            _pending=fresh;
            var committed=await fresh;
            if(!ReferenceEquals(session,_bridge.SessionIdentity)||!ReferenceEquals(session,_session))return false;
            if(!committed)_dirty=true;
            return committed&&_projectionFailure is null;
        }
        finally{_saving=false;}
    }

    public override void _ExitTree()
    {
        if(_bridge is not null&&GodotObject.IsInstanceValid(_bridge))_bridge.PlayTimeBoundary-=OnBoundary;
        foreach(var vehicle in _vehicles)if(GodotObject.IsInstanceValid(vehicle))vehicle.ReleaseForSessionBoundary();
    }
}
