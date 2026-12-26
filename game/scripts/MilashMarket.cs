using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Urman.Godot;

public partial class MilashMarket : Node3D
{
    internal Vector3 Outside { get; set; }
    internal InteractionTarget Counter => _beltButton;
    internal InteractionTarget Payment => _paymentRay;
    private FirstPersonController? _player;
    private RuntimeBridge? _bridge;
    private object? _session;
    private Task _cartWrite = Task.CompletedTask;
    private bool Winter => VillageSeason.Winter;
    private bool Active => IsVisibleInTree() && _bridge?.CurrentZoneId is "village_day" or "zirat_road" or "kara_urman_night";

    internal IEnumerable<Action> BuildJobs()
    {
        _bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        _skipShopMusic = DisplayServer.GetName() == "headless";
        VisibilityChanged += () => { if (!IsVisibleInTree()) StopShopMusic(); };
        foreach (var job in BuildShellJobs()) yield return job;
        yield return BuildCheckout;
        foreach (var job in BuildShelfJobs()) yield return job;
        yield return BuildSurveillance;
    }

    internal Node3D BuildAccountDisplay()
    {
        var mount = new Node3D { Name = "CustomerAccount", Position = new(3.783f, 1.048f, 3.17f),
            RotationDegrees = new(-18f, 162f, 0) };
        AddChild(mount);
        var trim = TillFinish("282e31", .54f);
        var lcd = ShellGlow("12352e", .46f);
        ShellPanel(this, "AccountBase", new(3.78f,.891f,3.211f), new(.208f,.022f,.163f), trim);
        ShellPanel(this, "AccountStand", new(3.78f,.964f,3.212f), new(.042f,.14f,.041f), trim);
        ShellPanel(mount, "Bezel", Vector3.Zero, new(.274f,.177f,.047f), trim);
        ShellPanel(mount, "LCD", new(0,.006f,.025f), new(.248f,.14f,.005f), lcd, false);
        ShellPanel(mount, "Power", new(.105f,-.076f,.024f), new(.012f,.004f,.003f), ShellGlow("7cf4a1", 1.15f), false);
        Caption(mount, new(0,.035f,.029f), "ХИСАП", .137f, new Color("b1ffc0"));
        Caption(mount, new(0,-.021f,.029f), "Мансур", .098f, new Color("f7f4be"));
        return mount;
    }

    internal bool ContainsPoint(Vector3 point)
    {
        var p = ToLocal(point);
        return Mathf.Abs(p.X) < 4.24f && Mathf.Abs(p.Z) < 4.55f && p.Y is > -.21f and < 3.25f;
    }

    internal bool TryGetExitWaypoint(Vector3 feet, out Vector3 waypoint, out string label)
    {
        var p = ToLocal(feet);
        waypoint = Outside;
        label = "Выход из магазина";
        if (p.Z >= ShellDoorTrack)
        {
            label = "Спуститесь на улицу";
            return p.Z < 7.3f && Mathf.Abs(p.X) < 1.15f && p.Y is > -1.45f and < 1f;
        }
        if (!ContainsPoint(feet)) return false;
        if (Mathf.Abs(p.X) <= .68f) return true;

        // The middle aisle points at the sliding doors. Connect the side
        // aisles across the clear strips behind the racks or before the till.
        var cross = p.Z < -2.22f ? -2.55f : p.Z > 3.78f ? 4.02f : 2.15f;
        var alongRack = p.Z is > -2.22f and < 2.02f;
        label = alongRack ? "Пройдите вдоль полки к кассе" : "Центральный проход";
        waypoint = ToGlobal(new Vector3(alongRack ? p.X : 0f, .05f, cross));
        return true;
    }

    private InteractionTarget Target(Node3D parent, string key, string prompt, Vector3 at, Vector3 size, Action press)
    {
        var target = new InteractionTarget
        {
            Name = "Use-" + key, Position = at, CollisionLayer = 4, CollisionMask = 0,
            InteractionId = "urman.chapter1:local/" + (key == "counter" ? "shop-counter" : "milash-" + key),
            Prompt = prompt,
            PresentationRepeatAvailable = () => true,
            PresentationGate = () => Active && _player is { VehicleControlled: false }
                && (key == "window-punch" || ContainsPoint(_player.GlobalPosition)),
            PresentationRepeat = press
        };
        target.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        parent.AddChild(target);
        target.SetMeta("runtimeStateOwner", "RuntimeBridge");
        if (key == "counter") target.AddToGroup("village_shop_counter");
        return target;
    }

    private static string ItemTitle(int id) => MilashStock.Get(id).Title;
    private static int ItemPrice(int id) => MilashStock.Get(id).Price;
    private void Hint(string text) => _player?.NotifyTraversal(text);

    private bool Pick(int id)
    {
        var sku = MilashStock.Get(id).Sku;
        if (sku is "tea" or "matches" or "batteries"
            && (CartItems().Contains(id) || _bridge?.ShopLedger().Any(item => item.Sku == sku) == true))
        {
            Hint("Уже взяли. Для этой покупки достаточно одной упаковки.");
            return false;
        }
        if (!TryAddToCart(id)) return false;
        CartChanged();
        return true;
    }

    private void CartChanged()
    {
        var ids = CartItems();
        RefreshStock(ids);
        _cartWrite = WriteCart(_cartWrite, _session, ids);
    }

    private async Task WriteCart(Task previous, object? session, int[] ids)
    {
        try
        {
            await previous;
            if (_bridge is not null && session != null && ReferenceEquals(session, _bridge.SessionIdentity))
                _ = await _bridge.SaveMilashCartAsync(ids);
        }
        catch (Exception error) { GD.PushError($"Milash cart: {error.Message}"); }
    }

    private async Task<RuntimeBridge.TillResult> BuyAsync(int[] ids)
    {
        var session = _session;
        await _cartWrite;
        if (_bridge is null || session == null || !ReferenceEquals(session, _bridge.SessionIdentity)) return default;
        if (!await _bridge.SaveMilashCartAsync(ids))
            return new(false, false, "Не удалось записать состав тележки. Оплата не прошла. Попробуйте ещё раз.");
        if (!ReferenceEquals(session, _bridge.SessionIdentity)) return default;
        return await _bridge.CheckoutMilashAsync(ids);
    }

    private void MarkGlassBroken()
    {
        if (_bridge?.SessionIdentity != null)
            _ = _bridge.DispatchWorldPropsAsync(new JsonArray(new JsonObject { ["propId"] = "milash/window", ["broken"] = true }));
    }

    public override void _PhysicsProcess(double delta)
    {
        _bridge ??= GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        if (_bridge == null || _trolleys.Count == 0) return;
        UpdateShopLight();
        if (!ReferenceEquals(_session, _bridge.ProjectionSessionIdentity))
        {
            StopShopMusic();
            _session = _bridge.ProjectionSessionIdentity;
            _taken.Clear();
            foreach (var fx in _fractures) StopFracture(fx);
            ResetColdAisle();
            var ids = _bridge.SavedMilashCart();
            LoadCart(ids);
            RefreshStock(ids);
            SetGlassBroken(_session != null && _bridge.SelectWorldProps().TryGetProperty("milash/window", out var pane)
                && pane.TryGetProperty("broken", out var broken) && broken.ValueKind == System.Text.Json.JsonValueKind.True);
        }
        if (!IsInstanceValid(_player)) _player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        if (_player is not { SessionTransitionActive: true })
            UpdateShelfArt(_player is not null && Active
                ? _player.GlobalPosition.DistanceSquaredTo(GlobalPosition) : float.PositiveInfinity);
        TickSurveillance(delta);
        if (_player == null || !Active || _player.GlobalPosition.DistanceSquaredTo(GlobalPosition) > 225)
        {
            StopShopMusic();
            if (_heldTrolley != null) ReleaseCart();
            if (IsInstanceValid(_sample)) _sample!.Visible = false;
            return;
        }
        var p = ToLocal(_player.GlobalPosition);
        TickShell(delta, p);
        TickShopMusic((float)delta, p);
        TickShelves(delta, p);
        TickCheckout(delta, _player, p);
    }
}
