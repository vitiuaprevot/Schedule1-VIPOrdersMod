using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders;

/// <summary>What this player has been paid for orders since the game loaded. Street Bets looks these up by name, so the names have to stay.</summary>
public static class VipSales
{
    private static readonly List<long> Paid = new();

    public static long Total => Paid.Sum();
    public static int Deals => Paid.Count;
    /// <summary>The biggest one after the first so many deals.</summary>
    public static long Biggest(int since) => Paid.Skip(Math.Max(0, since)).DefaultIfEmpty(0).Max();

    internal static void Add(long pay) => Paid.Add(pay);
    internal static void Forget() => Paid.Clear();
}
