using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>Corner: out of the client's sight, but a few steps from it. Best first.</summary>
public enum Cover { Corner, Behind, Open }

public readonly record struct Place(float X, float Y, float Z, float FromClient, float FromPlayer, Cover Cover);

public static class HidingPlaces
{
    private const float Nearest = 15f, Farthest = 35f, Unseen = 20f, Apart = 10f;

    /// <summary>Up to <paramref name="count"/> places, best first. Places that are as good as each other keep their order.</summary>
    public static List<Place> Choose(IEnumerable<Place> places, int count)
    {
        var chosen = new List<Place>();
        foreach (var place in places.Where(p => p.FromClient is >= Nearest and <= Farthest && p.FromPlayer >= Unseen).OrderBy(p => p.Cover))
        {
            if (chosen.Count == count) break;
            if (chosen.All(c => Metres(c, place) >= Apart)) chosen.Add(place);
        }
        return chosen;
    }

    private static double Metres(Place a, Place b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2));
}
