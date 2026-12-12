using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class PauseMenuUi
{
    private void AddWinterRoadButton(HBoxContainer row)
    {
        if (GetParent() is not Act1DemoRoot game) return;
        var road = ShellButton("WinterRoad", "Кара-Урман");
        road.CustomMinimumSize = new(0, 48);
        road.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(road);
        PauseChanged += open =>
        {
            if (!open) return;
            foreach (var sibling in row.GetChildren().OfType<Control>())
                if (sibling.Name=="Season" || sibling.Name=="ToggleDay") sibling.Visible=!game.OnWinterRoad;
            road.Text = game.OnWinterRoad ? "Обратно" : "Кара-Урман";
            road.TooltipText = game.OnWinterRoad ? "Вернуться к месту отправления" : "Зимний район у реки";
        };
        road.Pressed += () =>
        {
            if (_shutdownRequested || !IsOpen || _activeAsyncActions > 0) return;
            Resume();
            game.ToggleWinterDistrict();
        };
    }
}

// One session, one fleet, one set of building controllers. The streets are
// offset from the old settlement so no old terrain collision needs disabling.
// Buildings keep their parents, persistent IDs, subscriptions and children.
public partial class Act1DemoRoot
{
    private Node3D? _winter;
    private object? _winterSession;
    private Act1ConnectedWorld? _winterWorld;
    private PlayerTransform? _returnPose;
    private bool _winterLoading;
    private int _winterDelivery;
    private object? _deliverySession;
    private Vector3 _winterSafe;
    private Vector3 _oldMarketApproach;
    private ulong _weatherTick;
    private readonly Dictionary<Node3D, Transform3D> _oldLocations = new();
    private readonly Dictionary<Camera3D, global::Godot.Environment?> _oldSkies = new();
    private readonly List<DirectionalLight3D> _oldSuns = new();
    private readonly Dictionary<Camera3D,float> _oldFar = new();
    private readonly List<(GeometryInstance3D Mesh, float Far, GeometryInstance3D.ShadowCastingSetting Shadow)> _winterDetail = new();
    private Func<Vector3, (Vector3 Position, float Ground)>? _winterGuard;
    internal bool OnWinterRoad => _winter is not null && !_winterLoading;

    internal PlayerTransform WinterReturnPose(FirstPersonController player) =>
        _returnPose is not null && ReferenceEquals(_winterSession, _bridge?.ProjectionSessionIdentity)
        ? _returnPose : player.CapturePortableTransform();

    internal async void ToggleWinterDistrict()
    {
        if (_winterLoading || _changingVillage || _menuBusy || _photoNivaDriving || _orderlyShutdownRequested || IntroVisible
            || MainMenuVisible || _main is not { } main || _bridge is not { } bridge
            || _player is not { ModalOpen:false, SessionTransitionActive:false } player) return;
        if (player.VehicleControlled || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: not null })
        {
            player.NotifyTraversal("Выйдите из машины и освободите руки.");
            return;
        }
        if (_winter is not null)
        {
            if (_winterWorld?.VehicleFleet?.SetWinterValley(null) != true)
            {
                player.NotifyTraversal("Дождитесь остановки машины и окончания сохранения.");
                return;
            }
            ReturnFromWinter(true);
            return;
        }
        if (bridge.CurrentZoneId != "village_day" || !VillageSeason.Winter || FirstPersonController.DetachedWorldGuard is not null)
        {
            player.NotifyTraversal("Кара-Урман доступен с улицы деревни зимой.");
            return;
        }
        _winterLoading = true;
        var session = bridge.ProjectionSessionIdentity;
        try
        {
            if (!await main.ExpandStreetAsync() || main.ConnectedWorld is not { IsBuilt: true, VehicleFleet: { } fleet } world
                || world.ActiveZoneId != "village_day" || !await fleet.CompleteLoadedProjectionAsync())
                throw new InvalidOperationException("Village and fleet must finish loading first.");
            if (!ReferenceEquals(session, bridge.ProjectionSessionIdentity) || player.ModalOpen || player.VehicleControlled) return;
            player.SetSessionTransition(true);
            _winterWorld = world;
            _winterSession = session;
            _returnPose = player.CapturePortableTransform();
            _winter = GD.Load<PackedScene>("res://scenes/valley/winter.tscn").Instantiate<Node3D>();
            var map = _winter;
            map.Position = new(2048,0,0);
            map.Set("campaign",true);
            map.Set("live_player",player);
            map.Set("low",player.GraphicsPreset.Equals("low",StringComparison.OrdinalIgnoreCase));
            map.Set("live_car",fleet.Vehicles.First(v => v.Definition.Kind == VehicleKind.Niva));
            world.AddChild(map);
            for (int i=0; i<120 && !map.Get("ready_for_input").AsBool(); i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!IsInstanceValid(map) || !map.IsInsideTree() || !ReferenceEquals(session,bridge.ProjectionSessionIdentity))
                    throw new InvalidOperationException("Session changed during district load.");
            }
            if (!map.Get("ready_for_input").AsBool()) throw new InvalidOperationException("Winter terrain not ready.");
            if (!ReferenceEquals(_deliverySession,session))
            {
                _deliverySession=session;
                _winterDelivery=fleet.WinterDelivery;
            }
            map.Call("set_delivery",_winterDelivery);
            PlaceWinterBuildings(world,map);
            foreach (var light in world.FindChildren("*","DirectionalLight3D",true,false).OfType<DirectionalLight3D>())
                if (!map.IsAncestorOf(light) && light.IsVisibleInTree()) { _oldSuns.Add(light); light.Hide(); }
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (!fleet.SetWinterValley(map)) throw new InvalidOperationException("Vehicle transfer unavailable.");
            var feet=map.Call("_point",new Vector2(38.85f,-3.3f),.08f).AsVector3();
            _winterSafe=map.ToGlobal(feet);
            player.OnWinterGround(map,world);
            FirstPersonController.DetachedWorldGuard = _winterGuard = WinterBounds;
            player.ApplyZoneSpawn(_winterSafe,-21.83f);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var niva=fleet.Vehicles.First(v=>v.Definition.Kind==VehicleKind.Niva);
            GD.Print($"winter-campaign live={_oldLocations.Count} shop={world.Market?.IsInsideTree()} niva={niva.PlacementAvailable} player={player.GlobalPosition} targets={world.Market?.FindChildren("*","Area3D",true,false).Count} security={world.Market?.GetNodeOrNull<Camera3D>("SecurityFeed/SecurityLens")?.GlobalPosition}");
            player.NotifyTraversal("Кара-Урман  ·  G у цели  ·  Возврат через меню паузы");
        }
        catch (Exception ex)
        {
            GD.PushError($"Winter district: {ex}");
            if (IsInstanceValid(_winterWorld)) _winterWorld?.VehicleFleet?.SetWinterValley(null);
            ReturnFromWinter(true);
            if (IsInstanceValid(player)) player.NotifyTraversal("Переход пока недоступен. Дождитесь загрузки деревни.");
        }
        finally
        {
            _winterLoading=false;
            if (IsInstanceValid(player) && ReferenceEquals(session,bridge.ProjectionSessionIdentity)) player.SetSessionTransition(false);
        }
    }

    private void PlaceWinterBuildings(Act1ConnectedWorld world, Node3D map)
    {
        var core=world.GetNode<Node3D>("Act1CoreWorldGreybox");
        Transform3D Anchor(string key) => map.Call("district_anchor",key).AsTransform3D();
        void Move(Node3D node,Transform3D to)
        {
            _oldLocations.Add(node,node.GlobalTransform);
            node.GlobalTransform=to;
        }
        void Place(string key,Node3D root,params Node3D[] extras)
        {
            var dest=Anchor(key);
            var delta=dest*new Transform3D(root.GlobalBasis.Orthonormalized(),root.GlobalPosition).AffineInverse();
            foreach(var piece in extras) Move(piece,delta*piece.GlobalTransform);
            Move(root,delta*root.GlobalTransform);
        }
        var shop=world.Market ?? throw new InvalidOperationException("Milash missing");
        _oldMarketApproach=shop.Outside;
        var entrance=shop.ToLocal(shop.Outside);
        // SecurityFeed is a SubViewport. Its camera has no spatial parent,
        // so moving the shop does not move the lens placed in BuildSurveillance.
        var lens=shop.GetNodeOrNull<Camera3D>("SecurityFeed/SecurityLens");
        if (lens!=null)
        {
            var localLens=shop.GlobalTransform.AffineInverse()*lens.GlobalTransform;
            Move(lens,Anchor("milash")*localLens);
        }
        Place("milash",shop);
        shop.Outside=shop.ToGlobal(entrance);
        shop.SetMeta("entryApproach",shop.Outside);
        foreach (var (key,name) in new[] {
            ("mosque","VillageMosqueComplex"), ("school","OldSchool"), ("club","HouseOfCulture"),
            ("office","SovkhozOffice"), ("post","PostOffice"), ("council","EastStreetHorizonFacade"),
            ("police","FarBankPublic_police"), ("bakery","FarBankPublic_bakery"), ("dairy","FarBankPublic_dairy"),
            ("forestry","FarBankPublic_forestry"), ("bath","BabaiBathhouse") })
        {
            var live=core.FindChild(name,true,false) as Node3D ?? throw new InvalidOperationException(name);
            Place(key,live);
        }
        Place("babai",world.ZoneInstances["house_old_pc"],
            core.GetNode<Node3D>("Act1AuthoredExteriorKitPresentation/BabaiApproachDwellingFacade"));
        var kit=core.GetNode<Node3D>("FapExterior/FapClinicAuthoredKitPresentation");
        Place("fap",world.ZoneInstances["fap_clinic"],kit.GetNode<Node3D>("FapAuthoredFacade"),
            kit.GetNode<Node3D>("FapAuthoredEntryPorch"),kit.GetNode<Node3D>("FapAuthoredBench"));
        // Preserve the live interaction nodes. Cull only small static props
        // and trim, never a building shell, the minimap or chunks with LODs.
        foreach (var building in _oldLocations.Keys)
        {
            foreach(var mesh in building.FindChildren("*","MeshInstance3D",true,false).OfType<MeshInstance3D>())
            {
                if(mesh is not { Mesh:not null, VisibilityRangeBegin:0 } || mesh.Skin!=null) continue;
                float size=mesh.GetAabb().GetLongestAxisSize()*mesh.GlobalBasis.Scale.Abs().Length()*.58f;
                if (size>4 || size<=0) continue;
                var cutoff=size switch { <.18f=>13f, <.7f=>26f, <1.3f=>41f, <2.4f=>64f, _=>104f };
                _winterDetail.Add((mesh,mesh.VisibilityRangeEnd,mesh.CastShadow));
                if (mesh.VisibilityRangeEnd==0 || mesh.VisibilityRangeEnd>cutoff) mesh.VisibilityRangeEnd=cutoff;
                if(size<.9f) mesh.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
            }
        }
        var plot=core.GetNode<Node3D>("ZiratMemoryField/ZiratRoadsideAuthoredKitPresentation");
        var centre=(ZiratPlotLayout.NorthEastCorner+ZiratPlotLayout.SouthWestCorner)*.5f;
        Move(plot,Anchor("zirat")*new Transform3D(new Basis(Vector3.Up,Mathf.Pi*.5f),centre).AffineInverse());
    }

    private (Vector3,float) WinterBounds(Vector3 point)
    {
        if (!IsInstanceValid(_winter) || point.X<1024f) return (point,point.Y);
        var p=_winter!.ToLocal(point);
        var q=new Vector2(p.X,p.Z);
        if (!_winter.Call("_walkable",q).AsBool()) return (_winterSafe,_winterSafe.Y);
        _winterSafe=point;
        return (point,_winter.Call("_at",q).AsSingle());
    }

    private void ReleaseWinterGuard()
    {
        if (_winterGuard is not null && ReferenceEquals(FirstPersonController.DetachedWorldGuard,_winterGuard))
            FirstPersonController.DetachedWorldGuard=null;
        _winterGuard=null;
        if (IsInstanceValid(_player)) _player!.OnWinterGround(null,null);
    }

    private void ReturnFromWinter(bool movePlayer)
    {
        ReleaseWinterGuard();
        foreach(var (node,pose) in _oldLocations)
            if (IsInstanceValid(node) && node.IsInsideTree()) node.GlobalTransform=pose;
        _oldLocations.Clear();
        if (IsInstanceValid(_winterWorld) && _winterWorld!.Market is { } shop && IsInstanceValid(shop) && _oldMarketApproach!=Vector3.Zero)
        {
            shop.Outside=_oldMarketApproach;
            shop.SetMeta("entryApproach",shop.Outside);
        }
        foreach(var (camera,sky) in _oldSkies) if (IsInstanceValid(camera)) camera.Environment=sky;
        _oldSkies.Clear();
        foreach(var (camera,far) in _oldFar) if (IsInstanceValid(camera)) camera.Far=far;
        _oldFar.Clear();
        foreach(var (mesh,far,shadow) in _winterDetail) if (IsInstanceValid(mesh))
        {
            mesh.VisibilityRangeEnd=far;
            mesh.CastShadow=shadow;
        }
        _winterDetail.Clear();
        foreach(var sun in _oldSuns) if (IsInstanceValid(sun)) sun.Show();
        _oldSuns.Clear();
        _oldMarketApproach=Vector3.Zero;
        if (IsInstanceValid(_winter)) _winter!.QueueFree();
        if (movePlayer && _returnPose!=null && IsInstanceValid(_player)
            && ReferenceEquals(_winterSession,_bridge?.ProjectionSessionIdentity))
            _player!.ApplyPortableTransform(_returnPose);
        GD.Print($"winter-return moved={movePlayer} player={_player?.GlobalPosition} buildings={_oldLocations.Count} guard={_winterGuard!=null}");
        _winterWorld=null;
        _winter=null;
        _returnPose=null;
        _winterSession=null;
    }


    private bool _winterRequested = OS.GetCmdlineUserArgs().Contains("--winter-district");

    private void TickWinterDistrict()
    {
        if (_winterRequested && _playerSessionSelected && !_photoNivaDriving && !MainMenuVisible && !_menuBusy && !IntroVisible
            && _player is { ModalOpen:false, VehicleControlled:false } && _main?.ConnectedWorld is { IsBuilt:true, ActiveZoneId:"village_day" }
            && FirstPersonController.DetachedWorldGuard is null)
        {
            _winterRequested=false;
            GD.Print("winter-campaign requested");
            ToggleWinterDistrict();
        }
        if (_winterLoading || _winter is null) return;
        if (!IsInstanceValid(_winter) || !IsInstanceValid(_winterWorld) || _main?.ConnectedWorld!=_winterWorld
            || !ReferenceEquals(_winterSession,_bridge?.ProjectionSessionIdentity) || _winterWorld!.ActiveZoneId!="village_day"
            || MainMenuVisible || _player is null)
        {
            if (IsInstanceValid(_winterWorld)) _winterWorld?.VehicleFleet?.SetWinterValley(null);
            ReturnFromWinter(false);
            return;
        }
        var camera=GetViewport().GetCamera3D();
        if (camera is null) return;
        if (_oldSkies.TryAdd(camera,camera.Environment))
        {
            _oldFar.Add(camera,camera.Far);
            camera.Far=Math.Min(610f,camera.Far);
            camera.Environment=_winter.Get("sky_env").As<global::Godot.Environment>();
        }
        if (Time.GetTicksMsec()<_weatherTick) return;
        _weatherTick=Time.GetTicksMsec()+125;
        _winter.Set("mode",_player.VehicleControlled?0:1);
        _winter.Set("in_menu",_player.ModalOpen || _pauseMenu?.IsOpen==true);
        var snow=_winter.Get("air_node").AsGodotObject().Get("snow").As<MultiMeshInstance3D>();
        using var ray=PhysicsRayQueryParameters3D.Create(camera.GlobalPosition,camera.GlobalPosition+Vector3.Up*6,3,
            new global::Godot.Collections.Array<Rid>{_player.GetRid()});
        using var hit=camera.GetWorld3D().DirectSpaceState.IntersectRay(ray);
        snow.Visible=hit.Count==0 && _winterWorld.FacilityInteriorAt(camera.GlobalPosition).Length==0;
    }

    private bool HandleWinterKey(InputEvent input)
    {
        if (input is not InputEventKey { Pressed:true,Echo:false } key || _orderlyShutdownRequested) return false;
        if (_winterLoading)
        {
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (_player is not {ModalOpen:false} player || MainMenuVisible || IntroVisible) return false;
        if (key.PhysicalKeycode==Key.F7) ToggleWinterDistrict();
        else if (_winter!=null && !player.VehicleControlled && key.PhysicalKeycode==Key.H)
        {
            var radar=_winter.Get("minimap").As<Control>();
            radar.Set("hidden_by_player",!radar.Get("hidden_by_player").AsBool());
        }
        else if (_winter is null) return false;
        else if (key.PhysicalKeycode==Key.F5)
        {
            _winter.Set("night",!_winter.Get("night").AsBool());
            _winter.Call("_time_of_day");
        }
        else if (key.PhysicalKeycode==Key.F6) player.NotifyTraversal("Для смены сезона вернитесь из Кара-Урмана.");
        else if (key.PhysicalKeycode==Key.G && !player.VehicleControlled && _winterDelivery<4)
        {
            var goal=_winter.Call("_goal").AsGodotArray()[0].AsVector2();
            var feet=_winter.ToLocal(player.GlobalPosition);
            if (goal.DistanceTo(new Vector2(feet.X,feet.Z))>=9) return false;
            _winter.Call("set_delivery",++_winterDelivery);
            _winterWorld!.VehicleFleet!.SaveWinterDelivery(_winterDelivery);
            player.NotifyTraversal(_winterDelivery switch {
                1=>"Термос взят. Бригада у моста.", 2=>"Мост открыт. Доски остались у лесничества.",
                3=>"Настил можно закончить у оврага.", _=>"Путь через овраг открыт." });
        }
        else return false;
        GetViewport().SetInputAsHandled();
        return true;
    }
}
