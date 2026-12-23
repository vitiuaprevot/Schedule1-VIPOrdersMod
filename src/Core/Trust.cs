using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>How much each regular trusts the crew. A stranger is someone else every time, so they never do.</summary>
public sealed class Trust
{
    private const int Good = 2, Great = 5, Friend = 3;
    private readonly Dictionary<string, int> _deals;

    public Trust(IReadOnlyDictionary<string, int>? deals = null) =>
        _deals = (deals ?? new Dictionary<string, int>()).Where(d => d.Value > 0 && Voices.Regulars.Any(v => v.Id == d.Key)).ToDictionary(d => d.Key, d => Math.Min(d.Value, Great));

    public Dictionary<string, int> Deals => new(_deals);

    /// <summary>Counts a good deal. True when they'll pay more from now on.</summary>
    public bool Served(string id)
    {
        if (id == Voices.Stranger.Id) return false;
        int before = Percent(id);
        _deals[id] = Math.Min(Count(id) + 1, Great);
        return Percent(id) > before;
    }

    public void LetDown(string id) => _deals[id] = Math.Max(0, Count(id) - 2);

    /// <summary>For someone the crew cut off.</summary>
    public void Forget(string id) => _deals.Remove(id);

    public int Pay(string id, int pay) => (int)Math.Round(pay * (100 + Percent(id)) / 1000.0) * 10;

    public bool IsFriend(string id) => Count(id) >= Friend;

    /// <summary>
    /// Who warns the crew about this order, or null. Friends hear about most bad clients, and now and then they worry about a good one.
    /// </summary>
    /// <param name="away">Regulars who aren't around now.</param>
    public string? Warner(Random rng, Order order, IReadOnlyCollection<string>? away = null)
    {
        var friends = _deals.Keys.Where(id => IsFriend(id) && !order.Has(id) && away?.Contains(id) != true).OrderBy(id => id, StringComparer.Ordinal).ToList();
        if (friends.Count == 0 || rng.NextDouble() >= (order.Trap() != null ? 0.6 : 0.08)) return null;
        return friends[rng.Next(friends.Count)];
    }

    private int Count(string id) => _deals.TryGetValue(id, out int deals) ? deals : 0;
    private int Percent(string id) => Count(id) >= Great ? 20 : Count(id) >= Good ? 10 : 0;
}
