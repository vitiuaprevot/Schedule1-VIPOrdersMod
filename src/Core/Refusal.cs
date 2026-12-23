using System;
using System.Linq;

namespace VipOrders.Core;

/// <summary>Why a client won't take what someone's carrying, in their own words.</summary>
public static class Refusal
{
    /// <param name="packaged">Packaged units the player is carrying.</param>
    /// <param name="suitable">How many of those fit the order.</param>
    public static string Say(SharedOrder order, int packaged, int suitable, Func<string, string> effectName)
    {
        if (suitable >= order.Amount) return $"I need exactly {order.Amount}, and I'm not splitting your packages.";
        if (suitable > 0) return $"You've only got {suitable} of what I want. I need {order.Amount}.";
        var need = $"I need {order.Amount} units with {string.Join(" and ", order.Wanted.Select(effectName))}"
            + (order.Banned.Length > 0 ? $" and no {string.Join(" or ", order.Banned.Select(effectName))}." : ".");
        return (packaged > 0 ? "That's not what I asked for. " : "I don't see anything packaged. ") + need;
    }
}
