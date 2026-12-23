using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Product;
using VipOrders.Core;

namespace VipOrders;

/// <summary>The local player's packaged product and cash.</summary>
internal static class Inventory
{
    /// <summary>The products that would be handed over, or null if they don't add up to the exact amount.</summary>
    public static string[]? Pick(SharedOrder order)
    {
        var slots = Suitable(order);
        return Choose(slots, order.Amount)?.Select(p => slots[p.Slot].ItemInstance.ID).Distinct().ToArray();
    }

    /// <summary>True if the player has anything packaged that fits the order, however little.</summary>
    public static bool HasAny(SharedOrder order) => Suitable(order).Count > 0;

    public static bool Take(SharedOrder order)
    {
        var slots = Suitable(order);
        var picked = Choose(slots, order.Amount);
        if (picked == null) return false;
        foreach (var p in picked) slots[p.Slot].ChangeQuantity(-p.Count, false);
        return true;
    }

    public static void Pay(int amount) => MoneyManager.Instance.ChangeCashBalance(amount, true, true);

    /// <summary>An effect of something packaged the player is carrying, for test orders.</summary>
    public static string? AnyEffect() =>
        Packaged().Select(s => GameFacts.EffectsOf(s.ItemInstance.ID)?.FirstOrDefault()).FirstOrDefault(e => e != null);

    private static List<Stack>? Choose(List<ItemSlot> slots, int units) => Packages.Pick(
        slots.Select((s, i) => new Stack(i, s.ItemInstance.Cast<ProductItemInstance>().Amount, s.Quantity)), units);

    private static List<ItemSlot> Suitable(SharedOrder order) =>
        Packaged().Where(s => OrderBook.Suits(order.Wanted, order.Banned, GameFacts.EffectsOf(s.ItemInstance.ID))).ToList();

    private static List<ItemSlot> Packaged()
    {
        var slots = new List<ItemSlot>();
        foreach (var slot in PlayerInventory.Instance.GetAllInventorySlots())
        {
            var product = slot?.ItemInstance?.TryCast<ProductItemInstance>();
            if (product != null && product.AppliedPackaging != null && !slot!.IsLocked) slots.Add(slot);
        }
        return slots;
    }
}
