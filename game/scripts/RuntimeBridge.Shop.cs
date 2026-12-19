using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Urman.Core.Contracts;
using Urman.Core.Runtime;
using Urman.Core.World;

namespace Urman.Godot;

public partial class RuntimeBridge
{
    private const string PocketOwner = "player/pocket";
    private const string MilashCartKey = "milash/cart";
    private const string MilashBagKey = "milash/bag";
    private const int MilashCartCapacity = 6;

    // Product indices are local to the current shelf layout. Saves use stable SKUs.
    private static bool ValidMilashCart(int[] ids) => ids.Length <= MilashCartCapacity
        && ids.All(id => id >= 0 && id < MilashStock.Count);

    private static int[] ReadMilashCart(JsonElement props)
    {
        if (!props.TryGetProperty(MilashCartKey, out var cart) || cart.ValueKind != JsonValueKind.Object
            || !cart.TryGetProperty("skus", out var skus) || skus.ValueKind != JsonValueKind.Array
            || skus.GetArrayLength() is 0 or > MilashCartCapacity) return [];
        var ids = new int[skus.GetArrayLength()];
        for (int i = 0; i < ids.Length; i++)
        {
            if (skus[i].ValueKind != JsonValueKind.String) return [];
            var sku = skus[i].GetString();
            int id = 0;
            while (id < MilashStock.Count && MilashStock.Get(id).Sku != sku) id++;
            if (id == MilashStock.Count) return [];
            ids[i] = id;
        }
        return ids;
    }

    internal int[] SavedMilashCart() => _kernel is null ? [] : ReadMilashCart(SelectWorldProps());

    internal async Task<bool> SaveMilashCartAsync(int[] ids)
    {
        if (SessionIdentity is null || !ValidMilashCart(ids)) return false;
        if (SavedMilashCart().SequenceEqual(ids)) return true;
        var skus = ids.Select(id => MilashStock.Get(id).Sku).ToArray();
        return await DispatchWorldPropsAsync(new JsonArray(new JsonObject
            { ["propId"] = MilashCartKey, ["skus"] = JsonSerializer.SerializeToNode(skus) }));
    }

    internal readonly record struct TillResult(bool Committed, bool Saved, string? Reason = null);

    internal async Task<bool> PurchaseMilashCartAsync(int[] ids)
        => (await CheckoutMilashAsync(ids)).Committed;

    internal async Task<TillResult> CheckoutMilashAsync(int[] ids)
    {
        var session = SessionIdentity;
        if (session is null || ids.Length == 0 || !ValidMilashCart(ids)
            || FindPlayer() is not { VehicleControlled: false, ModalOpen: false } player
            || GetTree().GetFirstNodeInGroup("act1_connected_world") is not Act1ConnectedWorld world
            || world.FacilityInteriorAt(player.GlobalPosition) != "shop"
            || world.Market is not { } market
            || !(CanPay(market.Counter) || CanPay(market.Payment)))
            return new(false, false, "Подойдите к кассе и повторите оплату.");
        bool CanPay(InteractionTarget target) => player.GlobalPosition.DistanceTo(target.GlobalPosition) <= 3.4f
            && world.CanUsePublicBuildingInteraction(target.InteractionId);
        var result = await session.DispatchAsync(new GameCommand(
            $"shop.checkout:{Interlocked.Increment(ref _interactionSequence):D8}", "shop.checkout",
            JsonSerializer.SerializeToElement(new { ids })));
        if (!ReferenceEquals(session, SessionIdentity)) return default;
        if (result.Status != CommandStatus.Committed)
            return new(false, false, result.Error?.Message ?? "Не удалось записать покупку.");

        // The kernel has consumed the cart. Never turn a later checkpoint
        // failure into a retry that would resubmit those same products.
        var saved = false;
        try
        {
            QueueRuntimeStateChanged();
            saved = await SaveCheckpointAsync(force: true);
        }
        catch (Exception error)
        {
            GD.PushError($"Milash checkpoint after committed purchase: {error.Message}");
        }
        return ReferenceEquals(session, SessionIdentity) ? new TillResult(true, saved) : default;
    }

    public IReadOnlyList<ShopLedgerEntry> ShopLedger()
    {
        if (_kernel is null) return [];
        var props = SelectWorldProps();
        var ledger = new List<ShopLedgerEntry>();
        foreach (var product in ShopCatalog.All)
        {
            if (!props.TryGetProperty("shop/purchase/" + product.Sku, out var purchase)) continue;
            var title = purchase.TryGetProperty("title", out var name) ? name.GetString() : null;
            ledger.Add(new(product.Sku, product.ItemId, title ?? product.Title,
                title is null ? product.Unit : "1 шт.", HasPocketShopItem(product.Sku)));
        }
        if (props.TryGetProperty(MilashBagKey, out var bag) && bag.TryGetProperty("quantities", out var quantities))
        {
            for (int id = 0; id < MilashStock.Count; id++)
            {
                var product = MilashStock.Get(id);
                if (quantities.TryGetProperty(product.Sku, out var count) && count.TryGetInt32(out int quantity) && quantity > 0)
                    ledger.Add(new(product.Sku, "milash/" + product.Sku, product.Title, $"{quantity} шт.", false));
            }
        }
        return ledger;
    }

    public bool HasPocketShopItem(string sku)
    {
        if (_kernel is null || ShopCatalog.Find(sku) is not { } product
            || !_kernel.SelectState().TryGetProperty(CustodyStore.DefaultStateKey, out var stored)
            || stored.ValueKind != JsonValueKind.Array) return false;
        // The interaction ray checks this every physics tick. Only transactions
        // need editable custody objects. Read directly from the current snapshot.
        var expected = product.ItemId;
        foreach (var item in stored.EnumerateArray())
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("itemId", out var id) && id.ValueKind == JsonValueKind.String && id.ValueEquals(expected)
                && item.TryGetProperty("custodyOwnerId", out var owner) && owner.ValueKind == JsonValueKind.String
                && owner.ValueEquals(PocketOwner)) return true;
        return false;
    }

    public string ShopLedgerText()
    {
        var entries = ShopLedger();
        return entries.Count == 0 ? "Страница Мансура\n\nНовых покупок пока нет."
            : "Страница Мансура — на бабая\n\n" + string.Join("\n",
                entries.Select(entry => "• " + entry.Title + " — " + entry.Unit))
                + "\n\nПолучил Айдар.";
    }

    public async Task<bool> PurchaseShopItemAsync(string sku)
    {
        var session = SessionIdentity;
        if (session is null || ShopCatalog.Find(sku) is null || FindPlayer() is not { } player
            || player.VehicleControlled
            || GetTree().GetFirstNodeInGroup("act1_connected_world") is not Act1ConnectedWorld world
            || world.FacilityInteriorAt(player.GlobalPosition) != "shop"
            || !world.CanUsePublicBuildingInteraction("urman.chapter1:local/shop-counter")
            || GetTree().GetFirstNodeInGroup("village_shop_counter") is not Node3D counter
            || player.GlobalPosition.DistanceTo(counter.GlobalPosition) > 3.4f) return false;
        var result = await session.DispatchAsync(new GameCommand(
            $"shop.purchase:{sku}:{Interlocked.Increment(ref _interactionSequence):D8}", "shop.purchase",
            JsonSerializer.SerializeToElement(new { sku })));
        if (!ReferenceEquals(session, SessionIdentity)) return false;
        if (result.Status != CommandStatus.Committed)
        {
            player.NotifyTraversal(result.Error?.Message ?? "Не удалось записать покупку.");
            return false;
        }
        QueueRuntimeStateChanged();
        await SaveCheckpointAsync(force: true);
        return true;
    }

    public async Task<bool> TryUsePocketShopItemAsync(string sku, string useId)
    {
        if (sku == "matches") return useId == "bathhouse/stove" && await FireBathStoveAsync(purchasedMatches: true);
        var session = SessionIdentity;
        if (session is null || ShopCatalog.Find(sku) is not { } product
            || !product.Uses.Contains(useId, StringComparer.Ordinal)
            || GetTree().GetFirstNodeInGroup("act1_connected_world") is not Act1ConnectedWorld world
            || !world.CanUseShopSupply(sku, useId)) return false;
        var result = await session.DispatchAsync(new GameCommand(
            $"shop.use:{sku}:{Interlocked.Increment(ref _interactionSequence):D8}", "shop.use",
            JsonSerializer.SerializeToElement(new { sku, useId })));
        if (!ReferenceEquals(session, SessionIdentity) || result.Status != CommandStatus.Committed) return false;
        QueueRuntimeStateChanged();
        await SaveCheckpointAsync(force: true);
        return true;
    }

    private static CommandPlan HandleShopPurchase(GameCommand command, RuntimeCommandContext context)
    {
        var sku = command.Payload.GetProperty("sku").GetString()!;
        return PlanShopPurchases(context.State, [(sku, null)], new JsonArray(), []);
    }

    private static CommandPlan HandleMilashCheckout(GameCommand command, RuntimeCommandContext context)
    {
        var ids = command.Payload.GetProperty("ids").EnumerateArray().Select(id => id.GetInt32()).ToArray();
        // Consume only the live saved cart, in order, while holding the kernel dispatch lock.
        // A second checkout of the same snapshot sees an empty cart and cannot double-count it.
        if (ids.Length == 0 || !ValidMilashCart(ids)
            || !context.State.TryGetProperty(WorldPropsStateKey, out var props)
            || !ReadMilashCart(props).SequenceEqual(ids))
            return new CommandPlan(Rejection: new("shop-cart-changed", "Состав тележки изменился."));

        var supplies = new List<(string Sku, string? Title)>();
        var quantities = props.TryGetProperty(MilashBagKey, out var bag) && bag.TryGetProperty("quantities", out var saved)
            ? JsonNode.Parse(saved.GetRawText())!.AsObject() : new JsonObject();
        var products = ids.Select(id => MilashStock.Get(id)).ToArray();
        foreach (var product in products)
        {
            if (product.Sku is "matches" or "tea" or "batteries") supplies.Add((product.Sku, product.Title));
            else quantities[product.Sku] = checked((quantities[product.Sku]?.GetValue<int>() ?? 0) + 1);
        }
        var placement = new JsonArray(
            new JsonObject { ["propId"] = MilashBagKey, ["quantities"] = quantities },
            new JsonObject { ["propId"] = MilashCartKey, ["skus"] = new JsonArray() });
        var receipt = JsonSerializer.SerializeToElement(new
            { skus = products.Select(p => p.Sku), total = products.Sum(p => p.Price), account = "mansur" });
        return PlanShopPurchases(context.State, supplies, placement, [new("shop.checkout.recorded", receipt)]);
    }

    private static CommandPlan PlanShopPurchases(JsonElement state, List<(string Sku, string? Title)> supplies,
        JsonArray placement, List<EventDraft> events)
    {
        var claims = new List<ResourceClaim>();
        var effects = new List<StateEffect>();
        if (supplies.Count > 0)
        {
            var items = ReadCustodyItems(state);
            foreach (var (sku, title) in supplies)
            {
                if (ShopCatalog.Find(sku) is not { } product)
                    return new CommandPlan(Rejection: new("shop-unknown-product", "Такого товара нет."));
                var key = "shop/purchase/" + sku;
                if (state.TryGetProperty(WorldPropsStateKey, out var props) && props.TryGetProperty(key, out _))
                    return new CommandPlan(Rejection: new("shop-already-received", "Эта покупка уже записана на бабая."));
                if (items.Any(item => item["itemId"]?.GetValue<string>() == product.ItemId))
                    return new CommandPlan(Rejection: new("shop-item-already-owned", "Предмет уже получен."));
                items.Add(new JsonObject { ["itemId"] = product.ItemId, ["custodyOwnerId"] = PocketOwner, ["condition"] = new JsonObject() });
                var row = new JsonObject { ["propId"] = key, ["itemId"] = product.ItemId, ["account"] = "mansur",
                    ["quantity"] = 1, ["received"] = true };
                if (title is not null) row["title"] = title;
                placement.Add(row);
                claims.Add(new("item/" + product.ItemId, "shop/custody/" + sku, WorldPropsClaimScope, ResourceClaimMode.Exclusive));
                events.Add(new("shop.purchase.recorded", JsonSerializer.SerializeToElement(new { sku, itemId = product.ItemId, account = "mansur" })));
            }
            effects.Add(new(StateEffectOperation.Set, CustodyStore.DefaultStateKey, JsonSerializer.SerializeToElement(items)));
        }
        effects.Add(new(StateEffectOperation.Set, WorldPropsStateKey, WritePlacement(state, JsonSerializer.SerializeToElement(placement))));
        return new CommandPlan(Effects: effects, Events: events, Claims: claims);
    }

    private CommandPlan HandleShopUse(GameCommand command, RuntimeCommandContext context)
    {
        var sku = command.Payload.GetProperty("sku").GetString()!;
        var useId = command.Payload.GetProperty("useId").GetString()!;
        if (ShopCatalog.Find(sku) is not { } product || !product.Uses.Contains(useId, StringComparer.Ordinal))
            return new CommandPlan(Rejection: new("shop-invalid-use", "Этот предмет здесь не подходит."));
        if (sku == "matches") return PlanBathIgnition(context.State, _playTimeSeconds, purchasedMatches: true);
        var operations = JsonSerializer.SerializeToElement(new[] { new { op = "consume", itemId = product.ItemId, ownerId = PocketOwner } });
        var plan = CustodyStore.PlanBatch(context.State, operations, "shop/custody/" + sku, WorldPropsClaimScope);
        if (plan.Effects is null || plan.Effects.Any(effect => effect.Operation == StateEffectOperation.Increment)) return plan;
        var effects = plan.Effects.ToList();
        var placement = JsonSerializer.SerializeToElement(new[] { new { propId = "shop/used/" + sku, useId, used = true } });
        effects.Add(new StateEffect(StateEffectOperation.Set, WorldPropsStateKey, WritePlacement(context.State, placement)));
        return plan with { Effects = effects };
    }
}
