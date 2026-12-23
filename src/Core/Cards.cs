using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VipOrders.Core;

/// <summary>Everything clients want now, as text for other mods.</summary>
public static class Cards
{
    public static string[] Of(SharedOrder? order, SharedParty? party)
    {
        var all = new List<string>();
        // Both clients of a job want the same.
        if (order is { Stage: Stage.Offered or Stage.Open } o) all.Add(Card(o.Contact, o.Amount * (o.IsJob ? 2 : 1), o.Pay * (o.IsJob ? 2 : 1), o.Wanted, o.Banned));
        if (party != null) all.AddRange(party.Guests.Where(g => !g.Served).Select(g => Card(g.Contact, g.Amount, g.Pay, g.Wanted, g.Banned)));
        return all.ToArray();
    }

    private static string Card(string contact, int amount, int pay, string[] wanted, string[] banned) => string.Join("\t",
        Voices.Get(contact).Name, amount.ToString(CultureInfo.InvariantCulture), pay.ToString(CultureInfo.InvariantCulture), string.Join(",", wanted), string.Join(",", banned));
}
