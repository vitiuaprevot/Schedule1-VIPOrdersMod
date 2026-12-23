using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Product;
using Il2CppScheduleOne.Product.Packaging;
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

    /// <summary>What the client says about the player's packaged product when they won't take it.</summary>
    public static string WhyNot(SharedOrder order) =>
        Refusal.Say(order, Units(Packaged()), Units(Suitable(order)), GameFacts.NameOf);

    /// <summary>Everything packaged the player is carrying, for the log.</summary>
    public static string Describe() => string.Join("; ", Packaged().Select(s =>
        $"{Units(new List<ItemSlot> { s })} x {s.ItemInstance.ID} [{string.Join(", ", GameFacts.EffectsOf(s.ItemInstance.ID) ?? new[] { "unknown product" })}]"));

    private static int Units(List<ItemSlot> slots) => slots.Sum(s => s.ItemInstance.Cast<ProductItemInstance>().Amount * s.Quantity);

    // What a robber has, and what's on its way back. Normal deals touch neither.
    private static readonly List<ItemInstance> Stolen = new(), Owed = new();

    // Handed over, but the host hasn't answered yet.
    private static readonly List<ItemInstance> Held = new();

    public static void Forget() { Stolen.Clear(); Owed.Clear(); Held.Clear(); }
    /// <summary>For the save. A robber is gone after loading, so what they took counts as coming back too.</summary>
    public static Parcel[] Missing() => Owed.Concat(Stolen).Select(i => i.Cast<ProductItemInstance>())
        .Select(p => new Parcel(p.ID, p.PackagingID ?? "", (int)p.Quality, p.Quantity)).ToArray();

    public static void Restore(Parcel[]? parcels)
    {
        foreach (var parcel in parcels ?? System.Array.Empty<Parcel>())
        {
            if (parcel?.Product == null || Il2CppScheduleOne.Registry.GetItem(parcel.Product)?.TryCast<ProductDefinition>() is not { } product
                || Il2CppScheduleOne.Registry.GetItem(parcel.Packaging ?? "")?.TryCast<PackagingDefinition>() is not { } packaging) continue;
            var item = product.GetDefaultInstance(System.Math.Max(1, parcel.Count)).Cast<ProductItemInstance>();
            item.SetQuality((EQuality)System.Math.Clamp(parcel.Quality, 0, 4));
            item.SetPackaging(packaging);
            Owed.Add(item);
        }
    }

    public static void RobberBeaten() { Owed.AddRange(Stolen); Stolen.Clear(); }
    public static void RobberGone() => Stolen.Clear();

    /// <summary>Gives back what's owed. False while there's no room for all of it.</summary>
    public static bool GiveBack()
    {
        while (Owed.Count > 0)
        {
            if (!PlayerInventory.Instance.CanItemFitInInventory(Owed[0], Owed[0].Quantity)) return false;
            PlayerInventory.Instance.AddItemToInventory(Owed[0]);
            Owed.RemoveAt(0);
        }
        return true;
    }

    /// <summary>Takes it out of the player's hands until the host has answered, see <see cref="Settle"/>.</summary>
    public static bool Take(SharedOrder order)
    {
        var slots = Suitable(order);
        var picked = Choose(slots, order.Amount);
        if (picked == null) return false;
        foreach (var p in picked)
        {
            Held.Add(slots[p.Slot].ItemInstance.GetCopy(p.Count));
            slots[p.Slot].ChangeQuantity(-p.Count, false);
        }
        return true;
    }

    /// <summary>The deal went through.</summary>
    /// <param name="robbed">They took it without paying, so it may come back.</param>
    public static void Settle(bool robbed)
    {
        if (robbed) Stolen.AddRange(Held);
        Held.Clear();
    }

    /// <summary>There was no deal. False while there's no room for all of it.</summary>
    public static bool Undo()
    {
        Owed.AddRange(Held);
        Held.Clear();
        return GiveBack();
    }

    public static void Pay(int amount) => MoneyManager.Instance.ChangeCashBalance(amount, true, true);

    /// <summary>An effect of something packaged the player is carrying, for test orders.</summary>
    public static string? AnyEffect() =>
        Packaged().Select(s => GameFacts.EffectsOf(s.ItemInstance.ID)?.FirstOrDefault()).FirstOrDefault(e => e != null);

    /// <summary>The package sizes of everything carried with this effect.</summary>
    public static int[] SizesWith(string effect) => Packaged().Where(s => GameFacts.EffectsOf(s.ItemInstance.ID)?.Contains(effect) == true)
        .Select(s => s.ItemInstance.Cast<ProductItemInstance>().Amount).ToArray();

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
