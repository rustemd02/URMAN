using System;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string FirstNightSleepId = "urman.chapter1:interaction/first-night-sleep";
    private const string DaybedRestId = "urman.chapter1:local/babai/rest/daybed";
    private InteractionTarget? _restDaybed, _porchSeat;
    private BabaiRestView? _restView;

    private void BuildBabaiRest(Node3D room, InteractionTarget bed, Aabb cushion)
    {
        // Keep one ray surface for the cushion. An available story sleep owns
        // the whole surface, including its original AfterDispatch callback.
        _restDaybed = bed;
        var sofaEye = cushion.GetCenter() with { Y = cushion.End.Y + .76f };
        bed.PresentationRepeatAvailable = () => bed.InteractionId == DaybedRestId;
        bed.PresentationGate = () => bed.InteractionId == FirstNightSleepId || CanSitAtHome(room, bed);
        bed.PresentationRepeat = () => SitAtHome(room, bed, sofaEye,
            (room.GetNodeOrNull<Node3D>("BabaiTelevision/ScreenCenter") ?? room.GetNode<Node3D>("OldRadio")).GlobalPosition);

        // These are the two larch seat planks in babai_joinery, above the
        // existing .485 m boot bench contact. The centre of the deck stays free.
        var seat = new Vector3(StyleBenchmarkInteriorFactory.DoorX-.87f, .485f, 4.213f);
        var bench = new InteractionTarget
        {
            Name = "PorchBootBench", InteractionId = "urman.chapter1:local/babai/rest/porch",
            Prompt = "Присесть на крыльце", Position = seat + Vector3.Up*.052f,
            CollisionLayer = 4, CollisionMask = 0, PresentationRepeatAvailable = () => true
        };
        _porchSeat = bench;
        bench.AddChild(new CollisionShape3D { Name = "BenchSurface", Shape = new BoxShape3D { Size = new(.254f,.115f,.713f) } });
        bench.PresentationGate = () => CanSitAtHome(room, bench);
        bench.PresentationRepeat = () => SitAtHome(room, bench, seat + Vector3.Up*.76f,
            _babaiCat is not null && _yardCat is { } cat && ActiveZoneId is "house_old_pc" or "village_day"
                ? cat.GlobalPosition + Vector3.Up * .24f
                : room.ToGlobal(seat + new Vector3(1.55f,.385f,3.45f)));
        room.AddChild(bench);
        RefreshBabaiRest();
    }

    private void RefreshBabaiRest()
    {
        if (_restDaybed is not { } bed || _porchSeat is not { } bench || !IsInstanceValid(bed) || !IsInstanceValid(bench)) return;
        var bridge = _runtimeBridge;
        bool sleep = bridge?.IsInteractionAvailable(FirstNightSleepId) == true;
        bool home = BabaiWindowsActive && bridge is { SessionIdentity: not null, IsPhotoWorldPresentationDeferred: false }
            && (!bridge.IsPhotoWorldsCampaign || bridge.ActiveSceneId == "urman.fullgame:scene/pw-home");
        bool sit = home && !sleep;
        // A completed first-night ID also fails CanPhysicallyUseInteraction.
        // Switch its binding, never override that prerequisite in the bridge.
        bed.SetAuthoredBinding(sit ? DaybedRestId : FirstNightSleepId, sit ? "Сесть на диван" : "Лечь спать до утра", "");
        bed.SetPresentationEnabled(sleep || sit);
        bench.SetPresentationEnabled(home);
        if (_restView is { } view && (!home || (view.Seat == bed && !sit))) view.Stop();
    }

    private bool CanSitAtHome(Node3D room, InteractionTarget target)
    {
        if (_restView is not null || !BabaiWindowsActive || !target.IsVisibleInTree() || _lifeCue?.IsPresenting == true
            || LifePlayer() is not { ModalOpen:false, VehicleControlled:false, IsClimbingLadder:false,
                IsSliding:false, HasPhotoBookGrip:false, InIntro:false } player
            || !player.IsOnFloor() || _carryCoordinator is { HeldItem: not null } or { ActionInProgress:true }
            || player.GlobalPosition.DistanceSquaredTo(target.GlobalPosition) > 2.45f*2.45f) return false;
        var feet = room.ToLocal(player.GlobalPosition);
        if (feet.Y is < -.18f or > .25f) return false;
        return target == _porchSeat
            ? feet.Z > BabaiHousePlan.WallFront+.1f && feet.Z <= BabaiHousePlan.PorchEnd
                && Mathf.Abs(feet.X-StyleBenchmarkInteriorFactory.DoorX) < 1.2f
            : feet.X < 3.94f && feet.Z > BabaiHousePlan.ZalBack && feet.Z < BabaiHousePlan.Front;
    }

    private bool IsRestingAtHome(FirstPersonController player) =>
        _restView is { } view && IsInstanceValid(view) && view.Current && ReferenceEquals(view.Player, player)
        && player.UiModalOpen && !player.SessionTransitionActive;

    private void SitAtHome(Node3D room, InteractionTarget seat, Vector3 localEye, Vector3 focus)
    {
        if (!CanSitAtHome(room, seat) || LifePlayer() is not { } player || !player.CanStandAt(player.GlobalPosition)
            || _runtimeBridge is not { SessionIdentity: { } session } bridge || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None
            || OtherDominoesModalOpen()
            || (seat == _restDaybed && bridge.IsInteractionAvailable(FirstNightSleepId))) return;
        var source = player.GetNode<Camera3D>("Head/Camera3D");
        if (!source.Current) return;
        var before = Input.MouseMode;
        var revision = player.PresentationTransformRevision;
        var zone = ActiveZoneId;
        var view = new BabaiRestView
        {
            Name = "FamilyRestView", Player = player, Seat = seat, Source = source,
            Near = source.Near, Far = source.Far, Fov = source.Fov, CullMask = source.CullMask,
            KeepAspect = source.KeepAspect, Environment = source.Environment, Attributes = source.Attributes,
            Compositor = source.Compositor
        };
        if (seat == _porchSeat && _babaiCat is not null && ActiveZoneId is "house_old_pc" or "village_day")
        {
            view.SeatAction = CallCatFromPorch;
            view.SeatActionLabel = "Позвать кота";
        }
        else if (seat == _restDaybed && _televisionRemote is not null)
        {
            view.SeatAction = _televisionRemote;
            view.SeatActionLabel = "Пульт телевизора";
        }
        _restView = view;
        view.StillCurrent = () => IsInstanceValid(bridge) && ReferenceEquals(session, bridge.SessionIdentity)
            && ReferenceEquals(_runtimeBridge, bridge) && IsInstanceValid(player) && player.IsInsideTree()
            && player.PresentationTransformRevision == revision && player.UiModalOpen && !player.SessionTransitionActive
            && !player.VehicleControlled && IsInstanceValid(source) && source.IsInsideTree()
            // A different modal releases the captured mouse. The group-based
            // ownership check is needed only on acquisition and release.
            && view.Current && ActiveZoneId == zone && !player.InIntro && !GetViewport().GuiDisableInput
            && Input.MouseMode == Input.MouseModeEnum.Captured;
        view.Finished = Release;
        bridge.PlayTimeBoundary += OnBoundary;
        try
        {
            AddChild(view);
            // Freeze the pedestrian on the already grounded floor. Only the
            // temporary eye moves. Saving still reads the original feet and aim.
            player.SetModalOpen(true);
            Input.MouseMode = Input.MouseModeEnum.Captured;
            player.SetCaptureBodyHidden(true);
            view.Begin(room.ToGlobal(localEye), focus);
        }
        catch
        {
            view.Stop();
            throw;
        }

        void OnBoundary(string boundary)
        {
            if (boundary == "load-start") view.Stop();
        }

        void Release()
        {
            if (IsInstanceValid(bridge)) bridge.PlayTimeBoundary -= OnBoundary;
            if (!ReferenceEquals(_restView, view)) return;
            _restView = null;
            if (!IsInstanceValid(player) || !player.IsInsideTree() || player.VehicleControlled) return;
            player.SetCaptureBodyHidden(false);
            if (IsInstanceValid(source) && source.IsInsideTree() && view.Current) source.MakeCurrent();
            if (!IsInsideTree() || !IsInstanceValid(bridge) || !ReferenceEquals(session, bridge.ProjectionSessionIdentity)
                || !ReferenceEquals(player, GetTree().GetFirstNodeInGroup("player_controller"))
                || !player.UiModalOpen || OtherDominoesModalOpen()) return;
            player.SetModalOpen(false);
            Input.MouseMode = before;
        }
    }
}

// Local to a single visit to a chair. Never moves the controller, reparents
// its camera or creates a second player. The view owns input until the fade ends.
internal sealed partial class BabaiRestView : Camera3D
{
    internal FirstPersonController Player = null!;
    internal InteractionTarget Seat = null!;
    internal Camera3D Source = null!;
    internal Func<bool>? StillCurrent;
    internal Action? Finished;
    internal Action? SeatAction;
    internal string SeatActionLabel = "";
    private ColorRect _shade = null!;
    private Label _hint = null!;
    private Vector3 _eye;
    private float _pitch, _yaw, _fade, _elapsed;
    private bool _sitting, _leaving, _movementReleased;

    internal void Begin(Vector3 eye, Vector3 focus)
    {
        _eye = eye;
        var angles = Basis.LookingAt(focus-eye, Vector3.Up).GetEuler();
        _pitch = angles.X;
        _yaw = angles.Y;
        var overlay = new CanvasLayer { Name = "RestHint", Layer = 16 };
        AddChild(overlay);
        _hint = new Label
        {
            Text = $"Встать — {Player.InteractionHint} или движение",
            MouseFilter = Control.MouseFilterEnum.Ignore, Theme = UrmanUiTheme.For(Player.Accessibility),
            ThemeTypeVariation = UrmanUiTheme.Subtitle, HorizontalAlignment = HorizontalAlignment.Center
        };
        if (SeatAction is not null)
        {
            var key = InputBindingService.ActionHint("jump", Player.CurrentInputDevice == "gamepad");
            _hint.Text = $"{key} {SeatActionLabel}     {Player.InteractionHint} Встать";
        }
        overlay.AddChild(_hint);
        _hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        _hint.OffsetTop = -98;
        _hint.OffsetBottom = -44;
        _hint.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(UrmanUiTheme.Size.Subtitle*(float)Player.Accessibility.TextScale));
        _shade = new ColorRect { Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
        overlay.AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _sitting = Player.ReducedMotion;
        GlobalTransform = _sitting ? SittingPose() : Source.GlobalTransform;
        MakeCurrent();
        _hint.Visible = _sitting;
    }

    private Transform3D SittingPose() => new(Basis.FromEuler(new(_pitch,_yaw,0)), _eye);

    private void Look(Vector2 delta)
    {
        _yaw -= Mathf.DegToRad(delta.X);
        _pitch = Mathf.Clamp(_pitch-Mathf.DegToRad(delta.Y), -1.32f, 1.32f);
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (Finished is null || !Current || Input.MouseMode != Input.MouseModeEnum.Captured) return;
        GetViewport().SetInputAsHandled();
        if (inputEvent.IsActionPressed("pause") || inputEvent.IsActionPressed("ui_cancel")
            || inputEvent.IsActionPressed("interact"))
            _leaving = true;
        else if (_sitting && !_leaving && inputEvent.IsActionPressed("jump"))
            SeatAction?.Invoke();
        else if (!_leaving && inputEvent is InputEventMouseMotion motion)
            Look(motion.ScreenRelative * Player.MouseSensitivity);
    }

    public override void _Process(double delta)
    {
        if (Finished is null) return;
        if (StillCurrent?.Invoke() != true) { Stop(); return; }
        var dt = (float)delta;
        var moving = Input.GetVector("move_left","move_right","move_forward","move_backward").LengthSquared() > .04f;
        if (!moving) _movementReleased = true;
        if (_movementReleased && moving) _leaving = true;
        if (!_leaving) Look(Input.GetVector("look_left","look_right","look_up","look_down") * Player.GamepadLookSpeed * dt);

        // A brief blink conceals the change of viewpoint. A sweep between
        // the two poses could cross the sofa back or the porch balustrade.
        if (Player.ReducedMotion) { _sitting = !_leaving; _fade = 0; }
        else if (_sitting == _leaving)
        {
            _fade = Mathf.MoveToward(_fade, 1f, dt*7f);
            if (_fade >= 1) _sitting = !_leaving;
        }
        else _fade = Mathf.MoveToward(_fade, 0, dt*7f);
        _shade.Color = new(0,0,0,_fade);
        _hint.Visible = _sitting && !_leaving;
        _elapsed += dt;
        _hint.Modulate = new(1,1,1, Player.Accessibility.HighContrast || _elapsed < 5f ? 1f : .58f);
        GlobalTransform = _sitting ? SittingPose() : Source.GlobalTransform;
        if (_leaving && !_sitting && _fade == 0) Stop();
    }

    internal void Stop()
    {
        if (Finished is not { } release) return;
        Finished = null;
        StillCurrent = null;
        SeatAction = null;
        release();
        if (IsInsideTree() && !IsQueuedForDeletion()) QueueFree();
    }

    public override void _ExitTree() => Stop();
}
