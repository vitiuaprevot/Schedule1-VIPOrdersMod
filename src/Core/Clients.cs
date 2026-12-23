using System;

namespace VipOrders.Core;

/// <summary>Who the client really is. Only the host knows.</summary>
public enum Kind { Real, Sting }

/// <summary>How many orders have come in, and whether the last client was a bad one.</summary>
public readonly record struct History(int Orders, bool LastBad);

public static class Clients
{
    // Never two in a row, so 1 in 4 works out at about 1 in 5 overall.
    private const double Sting = 0.25;

    /// <param name="known">False for a regular who hasn't finished an order yet. The crew needs a voice to compare first.</param>
    public static Kind Roll(Random rng, History history, bool known) =>
        known && history.Orders >= 2 && !history.LastBad && rng.NextDouble() < Sting ? Kind.Sting : Kind.Real;

    public static bool SoundsOff(Random rng, Kind kind, bool regular) =>
        rng.NextDouble() < (kind == Kind.Real ? 1 / 6.0 : regular ? 0.7 : 0.5);

    /// <summary>Whether the meetup will move. The same for everyone, so it proves nothing.</summary>
    public static bool Moves(Random rng) => rng.Next(4) == 0;
}
