using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Urman.Godot;

// Keep a single set of controllers, mechanical state, body damage and radios.
// Only parking poses are district-specific. A load always starts in Act I.
public partial class VehicleFleet
{
    private readonly record struct Bay(Vector3 Position, float Yaw);
    private readonly Dictionary<string, Bay> _winterParking = new();
    private readonly Dictionary<string, Bay> _villageParking = new();
    private readonly Dictionary<string, VehicleDefinition> _villageDefinitions = new();
    private VehicleController? _hintDriver;
    private double _hintSeconds;
    private Node3D? _winterMap;
    private float _winterLimit;
    internal int WinterDelivery { get; private set; }
    internal void SaveWinterDelivery(int stage)
    {
        WinterDelivery = Math.Clamp(stage,0,4);
        MarkDirty();
    }
    internal bool InWinterValley => _winterMap is not null;

    private Bay WinterBay(VehicleController vehicle)
    {
        var niva = vehicle.Definition.Kind == VehicleKind.Niva;
        var p = niva ? new Vector2(36.42f, -11.6f) : new Vector2(39.69f, -13.1f);
        var yaw = niva ? Mathf.RadToDeg(2.86f) : 167f;
        var y = _winterMap!.Call("_at", p).AsSingle();
        return new Bay(_winterMap.ToGlobal(new(p.X, y + .06f, p.Y)), yaw);
    }

    /// <summary>Call after the destination collision geometry exists, on foot.</summary>
    public bool SetWinterValley(Node3D? map)
    {
        if (map == _winterMap) return true;
        if (Occupied is not null || _saving || _loading || _sessionProjectionPending) return false;
        if (map is not null && (InWinterValley || !map.IsInsideTree() || !map.HasMethod("_drivable")
            || !map.HasMethod("_field") || !map.HasMethod("_at"))) return false;

        if (map is not null)
        {
            _winterMap = map;
            _winterLimit = map.Call("pass_limit").AsSingle();
            foreach (var vehicle in _vehicles)
            {
                if (vehicle.Definition.Kind == VehicleKind.HorseCart) continue;
                var definition = vehicle.Definition;
                _villageDefinitions[definition.Id] = definition;
                _villageParking[definition.Id] = new(vehicle.GlobalPosition, vehicle.RotationDegrees.Y);
                var bay = WinterBay(vehicle);
                var destination = bay;
                if (_winterParking.TryGetValue(definition.Id, out var saved))
                {
                    var world = map.ToGlobal(saved.Position);
                    if (InWinterTerrain(world) && WinterTravel(world).Allowed)
                        destination = new(world, saved.Yaw);
                }
                vehicle.ChangeDistrict(definition with { Spawn = bay.Position, YawDegrees = bay.Yaw },
                    destination.Position, destination.Yaw);
            }
        }
        else
        {
            foreach (var vehicle in _vehicles)
            {
                var id = vehicle.Definition.Id;
                if (!_villageDefinitions.TryGetValue(id, out var definition)) continue;
                _winterParking[id] = new(_winterMap!.ToLocal(vehicle.GlobalPosition), vehicle.RotationDegrees.Y);
                var bay = _villageParking[id];
                vehicle.ChangeDistrict(definition, bay.Position, bay.Yaw);
            }
            _winterMap = null;
            _villageParking.Clear();
            _villageDefinitions.Clear();
        }
        _lastStandingFeet = null;
        _placementValidationDeferred = true;
        // Re-use the regular support, tyre and overlap tests after the physics
        // server has observed every moved body. Never force availability on.
        _projectionFrames = 2;
        MarkDirty();
        return true;
    }

    private void ResetWinterDistrict()
    {
        foreach (var vehicle in _vehicles)
            if (_villageDefinitions.TryGetValue(vehicle.Definition.Id, out var original))
                vehicle.RestoreDistrictDefinition(original);
        _winterMap = null;
        _villageParking.Clear();
        _winterParking.Clear();
        WinterDelivery = 0;
        _villageDefinitions.Clear();
    }

    private void ReadWinterParking(JsonElement props)
    {
        if (!props.TryGetProperty(FleetStateId, out var fleet) || fleet.ValueKind != JsonValueKind.Object
            || !fleet.TryGetProperty("winterParking", out var parked) || parked.ValueKind != JsonValueKind.Object) return;
        if (fleet.TryGetProperty("winterDelivery",out var delivery) && delivery.ValueKind==JsonValueKind.Number
            && delivery.TryGetInt32(out int stage) && stage is >= 0 and <= 4) WinterDelivery=stage;
        foreach (var vehicle in _vehicles)
        {
            var id = vehicle.Definition.Id;
            if (vehicle.Definition.Kind == VehicleKind.HorseCart || !parked.TryGetProperty(id, out var row)
                || row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != 4) continue;
            var numbers = new float[4];
            var valid = true;
            for (var i = 0; i < 4; i++)
                if (row[i].ValueKind != JsonValueKind.Number || !row[i].TryGetSingle(out numbers[i])
                    || !float.IsFinite(numbers[i])) { valid = false; break; }
            if (valid && Math.Abs(numbers[3]) <= 360)
                _winterParking[id] = new(new(numbers[0], numbers[1], numbers[2]), numbers[3]);
        }
    }

    private JsonArray CaptureParkedFleet()
    {
        var records = new JsonArray();
        var district = new JsonObject();
        foreach (var vehicle in _vehicles)
        {
            var id = vehicle.Definition.Id;
            var state = vehicle.Capture();
            if (_winterMap is not null && _villageParking.TryGetValue(id, out var original))
            {
                var p = original.Position;
                state["position"] = new JsonArray(p.X, p.Y, p.Z);
                state["yawDegrees"] = original.Yaw;
                state["steeringRadians"] = 0f;
                state["leanRadians"] = 0f;
                state["parkingBrake"] = true;
                _winterParking[id] = new(_winterMap.ToLocal(vehicle.GlobalPosition), vehicle.RotationDegrees.Y);
            }
            records.Add(state);
            if (_winterParking.TryGetValue(id, out var bay))
                district[id] = new JsonArray(bay.Position.X, bay.Position.Y, bay.Position.Z, bay.Yaw);
        }
        records.Add(new JsonObject
        {
            ["propId"] = FleetStateId, ["version"] = 1,
            ["occupiedId"] = InWinterValley ? null : Occupied?.Definition.Id,
            ["winterParking"] = district, ["winterDelivery"] = WinterDelivery
        });
        return records;
    }

    private bool InWinterTerrain(Vector3 position)
    {
        if (!position.IsFinite()) return false;
        var p = _winterMap!.ToLocal(position);
        if (Math.Abs(p.X) > 568f || p.Z < -648f || p.Z > _winterLimit) return false;
        // The deck, not the river bed, supports a car across the gap.
        var height = Math.Abs(p.X - 72f) <= 4.1f && Math.Abs(p.Z + 160f) <= 18f
            ? 4f : _winterMap.Call("_at", new Vector2(p.X, p.Z)).AsSingle();
        return Math.Abs(p.Y - height) < 2.5f;
    }

    private VehicleTravelDecision WinterTravel(Vector3 to)
    {
        if (!InWinterTerrain(to)) return new(false, "Здесь нет проезда.");
        var p = _winterMap!.ToLocal(to);
        return _winterMap.Call("_drivable", new Vector2(p.X, p.Z)).AsBool()
            ? new(true, string.Empty) : new(false, "Дорога закрыта. Здесь можно развернуться.");
    }

    internal float RoadShare(Transform3D pose,float wheelBase)
    {
        if (_winterMap is null) return 1f;
        var centre=_winterMap.ToLocal(pose.Origin);
        var axle=pose.Basis.Z*(wheelBase*.5f);
        var track=pose.Basis.X*.72f;
        float Grip(Vector3 p) => _winterMap.Call("road_grip",new Vector2(p.X,p.Z)).AsSingle();
        return .25f*(Grip(centre+axle+track)+Grip(centre+axle-track)
                    +Grip(centre-axle+track)+Grip(centre-axle-track));
    }

    private VehicleSurfaceKind WinterSurface(Vector3 position)
    {
        var p = _winterMap!.ToLocal(position);
        var field = _winterMap.Call("_field", new Vector2(p.X, p.Z)).AsColor();
        // Keep a continuous speed ceiling. Leaving the packed ruts changes
        // tyre grip, not the commanded speed or the state of the brake.
        return field.R <= .15f ? VehicleSurfaceKind.Road : VehicleSurfaceKind.Snow;
    }
}

public partial class VehicleController
{
    internal string WinterDashHint()
    {
        if (_noticeSeconds>0) return _notice;
        var pad=Driver?.CurrentInputDevice=="gamepad";
        if (pad && Math.Abs(Speed)<.5f) return ControlHint();
        var gear=!EngineRunning ? InputBindingService.ActionHint("carry_use",pad)+" завести"
            : ParkingBrake ? InputBindingService.ActionHint("crouch",pad)+" снять с ручника"
            : _mechanics?.GearLabel ?? "мотоцикл";
        return $"{Mathf.RoundToInt(Math.Abs(Speed)*3.6f)} км/ч   ·   {gear}"
            + (pad ? string.Empty : "   ·   F1 помощь");
    }

    private float _winterSlip;
    private float _winterWheel;
    private float _roadShare=1f;

    private float WinterSteering(float input,float dt)
    {
        var next = _fleet.RoadShare(GlobalTransform,Definition.WheelBase);
        _roadShare = Mathf.Lerp(_roadShare,next,1f-Mathf.Exp(-11f*dt));
        _mechanics!.PackedRoadFraction = _roadShare;
        var pace=Mathf.SmoothStep(1.5f,8f,Math.Abs(Speed));
        var releasing=Math.Abs(input)<.02f || input*_winterWheel<0;
        var rate=releasing ? 16f : Mathf.Lerp(15f,8f,pace);
        _winterWheel=Mathf.Lerp(_winterWheel,input,1f-Mathf.Exp(-rate*dt));
        if (input==0 && Math.Abs(_winterWheel)<.004f) _winterWheel=0;
        return _winterWheel;
    }

    internal void RestoreDistrictDefinition(VehicleDefinition definition)
    {
        Definition = definition;
        _winterSlip = _winterWheel = 0;
        _roadShare=1f;
        if (_mechanics!=null) _mechanics.PackedRoadFraction=null;
    }

    internal void ChangeDistrict(VehicleDefinition definition, Vector3 position, float yaw)
    {
        RestoreDistrictDefinition(definition);
        SetPlacementAvailability(false);
        GlobalPosition = position;
        RotationDegrees = new(0, yaw, 0);
        RememberSavedYaw(yaw);
        Speed = _steering = _motorcycleLean = _pitch = _lookYaw = 0;
        Velocity = Vector3.Zero;
        ParkingBrake = true;
        _mechanics?.Block();
        ApplySteeringCollision();
        UpdateVisuals(0);
        ResetPhysicsInterpolation();
    }

    // Only a steering input under service braking can start this short tail
    // slide. The controller still sweeps the yaw and checks actual side travel.
    private void WinterSlide(float dt, bool braking, ref float lateral, ref float yaw)
    {
        if (Speed < 1f || ParkingBrake) { _winterSlip = 0; return; }
        var pace = Mathf.SmoothStep(2f, 7f, Speed);
        var target = braking ? Mathf.Clamp(_steering * 3.8f, -1f, 1f) * pace : 0f;
        _winterSlip = Mathf.MoveToward(_winterSlip, target, dt * (braking ? 5f : 3.2f));
        var slide = _winterSlip * Mathf.Lerp(1f,.57f,_roadShare);
        lateral -= slide * Math.Min(.82f, Speed * .13f);
        yaw -= slide * .24f * dt;
    }
}
