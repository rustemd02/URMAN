using System.Collections.Generic;
using System.Text.Json.Nodes;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Stable world.props values. A missing switch in an older save follows dusk.
    private enum BabaiLightMode { Automatic = 0, Off = 1, On = 2 }

    private sealed record BabaiLightSwitch(string Key, InteractionTarget Target, MeshInstance3D Rocker,
        MeshInstance3D Shade, bool Ceiling)
    {
        public BabaiLightMode Mode { get; set; }
    }

    private readonly List<BabaiLightSwitch> _babaiLightSwitches = new(3);
    private readonly Dictionary<Light3D, BabaiLightSwitch> _babaiSwitchedLamps = new(4);

    private void BuildBabaiLightSwitches(Node3D room)
    {
        // The narrow pier left of the passage has .37 m clear of the architrave.
        // On the lamps, mount the key on the turned stem, under the shade lip.
        const float seniFace = BabaiHousePlan.LobbyBack + .06f;
        var ceiling = Mount(room, "ZalLightSwitch", "babai/zal-light", new(-3.85f, 1.36f, seniFace),
            0, 0, room.GetNode<MeshInstance3D>("CeilingLampShade"));
        _babaiSwitchedLamps.Add(room.GetNode<Light3D>("CeilingLampLight"), ceiling);
        _babaiSwitchedLamps.Add(room.GetNode<Light3D>("RoomFill"), ceiling);
        var bedside = Mount(room.GetNode<Node3D>("Bedroom/BedsideLampStem"), "BedsideSwitch", "babai/bedside-light",
            new(0, .119f, .056f), 0, BabaiHousePlan.Storey, room.GetNode<MeshInstance3D>("Bedroom/BedsideLampShade"));
        _babaiSwitchedLamps.Add(room.GetNode<Light3D>("Bedroom/BedsideGlow"), bedside);
        var attic = Mount(room.GetNode<Node3D>("Attic/AtticLampStem"), "AtticLampSwitch", "babai/attic-bed-light",
            new(-.056f, .119f, 0), -90, BabaiHousePlan.Loft, room.GetNode<MeshInstance3D>("Attic/AtticLampShade"));
        _babaiSwitchedLamps.Add(room.GetNode<Light3D>("Attic/AtticBedLamp"), attic);
        RefreshBabaiLightSwitches();
        RouteBabaiLightSwitches();

        BabaiLightSwitch Mount(Node3D owner, string name, string key, Vector3 at, float yaw, float floor, MeshInstance3D shade)
        {
            bool wall = floor == 0;
            var panel = new Node3D { Name = name, Position = at, RotationDegrees = Vector3.Up * yaw };
            owner.AddChild(panel);
            if (wall)
            {
                SBox(panel, null, "BakelitePlate", new(.10f, .13f, .025f), new(0, 0, .0125f),
                    Mat("e9debf", "plastic_abs"), shadow: false);
                SBox(panel, null, "Recess", new(.055f, .083f, .006f), new(0, 0, .027f),
                    Mat("514635", "painted"), shadow: false);
            }
            else
            {
                var mount = RuralPropGeometry.Tube(panel, "BrassCollar", new(0, 0, -.015f), new(0, 0, .002f),
                    .021f, Mat("b2945d", "metal"), 12);
                mount.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            var rocker = SBox(panel, null, "Rocker", wall ? new(.044f, .069f, .021f) : new(.021f, .030f, .016f),
                new(0, 0, wall ? .033f : .005f), Mat("365950", "plastic_abs"), shadow: false);
            var target = new InteractionTarget
            {
                Name = "UseSwitch", InteractionId = "urman.chapter1:local/" + key, CollisionLayer = 4, CollisionMask = 0,
                Position = wall ? new(0, 0, .06f) : new(0, .01f, .017f),
                PresentationRepeatAvailable = () => true
            };
            target.AddChild(new CollisionShape3D { Name = "SurfaceRay", Shape = new BoxShape3D
                { Size = wall ? new(.26f, .26f, .10f) : new(.21f, .15f, .105f) } });
            target.SetMeta("facilityTarget", true);
            target.SetMeta("worldPropId", key);
            target.SetMeta("runtimeStateOwner", "RuntimeBridge/world.props");
            var control = new BabaiLightSwitch(key, target, rocker, shade, wall);
            target.PresentationGate = CanReach;
            target.PresentationRepeat = () => CycleBabaiLight(control);
            panel.AddChild(target);
            _babaiLightSwitches.Add(control);
            PoseBabaiLightSwitch(control);
            return control;

            bool CanReach()
            {
                if (!BabaiWindowsActive || !target.IsVisibleInTree() || GetTree().Paused
                    || _runtimeBridge is not { SessionIdentity: { } session, IsPhotoWorldPresentationDeferred: false }
                    || !ReferenceEquals(_facilitySession, session) || _lifeCue?.IsPresenting == true
                    || LifePlayer() is not { ModalOpen: false, VehicleControlled: false, IsClimbingLadder: false,
                        InIntro: false, HasPhotoBookGrip: false, SessionTransitionActive: false } player
                    || _carryCoordinator is { HeldItem: not null } or { ActionInProgress: true }
                    || player.GlobalPosition.DistanceSquaredTo(target.GlobalPosition) > 2.45f * 2.45f) return false;
                var feet = room.ToLocal(player.GlobalPosition);
                return Mathf.Abs(feet.Y - floor) < .55f && feet.Z < BabaiHousePlan.Front
                    && feet.Z > (wall ? seniFace : BabaiHousePlan.Back)
                    && feet.X > BabaiHousePlan.West && feet.X < BabaiHousePlan.East;
            }
        }
    }

    private void RouteBabaiLightSwitches()
    {
        // The house can be reached on foot before the logical zone changes.
        bool active = BabaiWindowsActive && _runtimeBridge is { } bridge
            && (!bridge.IsPhotoWorldsCampaign || bridge.ActiveSceneId == "urman.fullgame:scene/pw-home");
        foreach (var control in _babaiLightSwitches)
            control.Target.SetPresentationEnabled(active);
    }

    private void CycleBabaiLight(BabaiLightSwitch control)
    {
        if (_facilityBusy || _runtimeBridge?.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None) return;
        // A three-position rocker uses the normal interaction binding for all
        // controls. The prompt always names the next detent, including reset.
        var (next, message) = control.Mode switch
        {
            BabaiLightMode.Automatic => (BabaiLightMode.Off, "Свет погас."),
            BabaiLightMode.Off => (BabaiLightMode.On, "Свет включён на полную яркость."),
            _ => (BabaiLightMode.Automatic, "Теперь яркость меняется со временем суток.")
        };
        var change = new JsonObject { ["propId"] = control.Key, ["mode"] = (int)next };
        _ = CommitFacilityProps(new JsonArray(change), message, control.Target.GlobalPosition, "ui_click", control.Target.IsAvailable);
    }

    private static void PoseBabaiLightSwitch(BabaiLightSwitch control)
    {
        var what = control.Ceiling ? "люстру в зале" : "ночник";
        var (prompt, tilt) = control.Mode switch
        {
            BabaiLightMode.Automatic => ("Погасить " + what, 0f),
            BabaiLightMode.Off => ("Включить " + what, -.30f),
            _ => ("Вернуть автоматическую яркость", .30f)
        };
        control.Target.Prompt = prompt;
        control.Rocker.Rotation = Vector3.Right * tilt;
    }

    private bool BabaiLampEnabled(Light3D lamp) =>
        !_babaiSwitchedLamps.TryGetValue(lamp, out var control) || control.Mode != BabaiLightMode.Off;

    private void RefreshBabaiLightSwitches()
    {
        var changed = false;
        foreach (var control in _babaiLightSwitches)
        {
            var mode = FacilityNumber(_facilityProps, control.Key, "mode") switch
            {
                1 => BabaiLightMode.Off,
                2 => BabaiLightMode.On,
                _ => BabaiLightMode.Automatic
            };
            if (mode == control.Mode) continue;
            control.Mode = mode;
            PoseBabaiLightSwitch(control);
            changed = true;
        }
        if (!changed) return;
        UpdateBabaiHouseLight(ActiveZoneId == "kara_urman_night");
        // Never relight a hidden interior during a load. The zone owner applies
        // the same predicate when the house next becomes visible.
        if (!BabaiWindowsActive) return;
        foreach (var lamp in _babaiSwitchedLamps.Keys)
        {
            bool enabled = BabaiLampEnabled(lamp);
            if (lamp.Visible == enabled) continue;
            lamp.Visible = enabled;
            ActiveLightCount += enabled ? 1 : -1;
        }
        SetMeta("activeLightCount", ActiveLightCount);
    }
}
