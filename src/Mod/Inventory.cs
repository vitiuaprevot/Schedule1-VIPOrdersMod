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
    public static bool Has(int units) => Packages.Pick(Read(out _), units) != null;

    public static bool Take(int units)
    {
        var picked = Packages.Pick(Read(out var slots), units);
        if (picked == null) return false;
        foreach (var p in picked) slots[p.Slot].ChangeQuantity(-p.Count, false);
        return true;
    }

    public static void Pay(int amount) => MoneyManager.Instance.ChangeCashBalance(amount, true, true);

    private static List<Stack> Read(out List<ItemSlot> slots)
    {
        slots = new List<ItemSlot>();
        var stacks = new List<Stack>();
        foreach (var slot in PlayerInventory.Instance.GetAllInventorySlots())
        {
            var product = slot?.ItemInstance?.TryCast<ProductItemInstance>();
            if (product == null || product.AppliedPackaging == null || slot!.IsLocked) continue;
            stacks.Add(new Stack(slots.Count, product.Amount, slot.Quantity));
            slots.Add(slot);
        }
        return stacks;
    }
}
