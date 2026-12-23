using System;

namespace VipOrders.Core;

/// <summary>Who the client really is. Only the host knows.</summary>
public enum Kind { Real, Sting, Setup }

/// <summary>How many orders have come in, whether the last client was a bad one, and how many more orders the police are watching.</summary>
public readonly record struct History(int Orders, bool LastBad, int Watched = 0);

public static class Clients
{
    // Never two in a row, so these work out at about 1 in 5 and 1 in 10 overall.
    private const double Sting = 2 / 7.0, Setup = 1 / 7.0, MostStings = 0.6;

    /// <param name="known">False for a regular who hasn't finished an order yet. The crew needs a voice to compare first.</param>
    /// <param name="cops">How many times as likely a cop is, see <see cref="Rat.Cops"/>.</param>
    public static Kind Roll(Random rng, History history, bool known, double cops = 1)
    {
        if (!known || history.Orders < 2 || history.LastBad) return Kind.Real;
        double sting = Math.Min(MostStings, (history.Watched > 0 ? Sting * 2 : Sting) * cops), roll = rng.NextDouble();
        return roll < sting ? Kind.Sting : roll < sting + Setup ? Kind.Setup : Kind.Real;
    }

    /// <summary>Whether someone follows the seller after a real deal.</summary>
    public static bool GetsTail(Random rng) => rng.Next(6) == 0;

    public static bool SoundsOff(Random rng, Kind kind, bool regular) =>
        rng.NextDouble() < (kind == Kind.Real ? 1 / 6.0 : regular ? 0.7 : 0.5);

    /// <summary>Whether an order is a two-person job.</summary>
    public static bool IsJob(Random rng, int level, int players) => level >= 2 && players >= 2 && rng.Next(4) == 0;

    /// <summary>Which of a job's two clients is the bad one, if the job's bad at all.</summary>
    public static (Kind Lead, Kind Partner) Split(Random rng, Kind kind, bool leadKnown, bool partnerKnown) =>
        leadKnown && (!partnerKnown || rng.Next(2) == 0) ? (kind, Kind.Real) : (Kind.Real, partnerKnown ? kind : Kind.Real);

    /// <summary>What asking for more money does. Someone who never plans to pay gives in easily, and hardly ever walks away.</summary>
    public static Answered Haggle(Random rng, Kind kind)
    {
        double roll = rng.NextDouble(), raise = kind == Kind.Real ? 0.45 : 0.75, walk = kind == Kind.Real ? 0.2 : 0.05;
        return roll < raise ? Answered.Raised : roll < raise + walk ? Answered.Walked : Answered.Firm;
    }

    /// <summary>Whether an order is in a hurry.</summary>
    public static bool IsRush(Random rng, int level) => level >= 2 && rng.Next(6) == 0;

    /// <summary>Whether the meetup will move. The same for everyone, so it proves nothing.</summary>
    public static bool Moves(Random rng) => rng.Next(4) == 0;
}
