using Godot;
using System;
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

    internal void Build()
    {
        _bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        BuildShell();
        BuildCheckout();
        BuildShelves();
    }

    internal bool ContainsPoint(Vector3 point)
    {
        var p = ToLocal(point);
        return Mathf.Abs(p.X) < 4.24f && Mathf.Abs(p.Z) < 4.55f && p.Y is > -.21f and < 3.25f;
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
                await _bridge.SaveMilashCartAsync(ids);
        }
        catch (Exception error) { GD.PushError($"Milash cart: {error.Message}"); }
    }

    private async Task<bool> BuyAsync(int[] ids)
    {
        var session = _session;
        await _cartWrite;
        if (_bridge is null || session == null || !ReferenceEquals(session, _bridge.SessionIdentity)) return false;
        await _bridge.SaveMilashCartAsync(ids);
        if (!ReferenceEquals(session, _bridge.SessionIdentity) || !await _bridge.PurchaseMilashCartAsync(ids)) return false;
        if (!IsInstanceValid(this) || !IsInsideTree() || !ReferenceEquals(session, _session)) return false;
        RefreshStock([]);
        return true;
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
        if (!ReferenceEquals(_session, _bridge.ProjectionSessionIdentity))
        {
            _session = _bridge.ProjectionSessionIdentity;
            _taken.Clear();
            ResetColdAisle();
            var ids = _bridge.SavedMilashCart();
            LoadCart(ids);
            RefreshStock(ids);
            SetGlassBroken(_session != null && _bridge.SelectWorldProps().TryGetProperty("milash/window", out var pane)
                && pane.TryGetProperty("broken", out var broken) && broken.ValueKind == System.Text.Json.JsonValueKind.True);
        }
        if (!IsInstanceValid(_player)) _player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        if (_player == null || !Active || _player.GlobalPosition.DistanceSquaredTo(GlobalPosition) > 225)
        {
            if (_heldTrolley != null) ReleaseCart();
            if (IsInstanceValid(_sample)) _sample!.Visible = false;
            return;
        }
        var p = ToLocal(_player.GlobalPosition);
        TickShell(delta, p);
        TickShelves(delta, p);
        TickCheckout(delta, _player, p);
    }
}
