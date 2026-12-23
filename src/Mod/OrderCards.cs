using System;

namespace VipOrders;

/// <summary>What clients want now, for other mods. The Mix Calculator finds this by name, so its name and its text mustn't change.</summary>
public static class OrderCards
{
    internal static Func<string[]>? Source { get; set; }

    /// <returns>For each client: name, amount, pay, wanted effects and unwanted effects, split by tabs. Effects are the game's ids, split by commas.</returns>
    public static string[] Current()
    {
        try { return Source?.Invoke() ?? Array.Empty<string>(); }
        catch (Exception) { return Array.Empty<string>(); } // another mod's button isn't worth an error
    }
}
