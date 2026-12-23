using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>How good a party is, from 0 to 100. Serving people lifts it, and keeping them waiting brings it down.</summary>
public sealed class Hype
{
    private const double Start = 30, PerGuest = 20, Patience = 30, LostPerSecond = 0.6, FullAt = 85;
    private double _waited;

    public Hype(int served = 0) => Level = Math.Min(100, Start + PerGuest * served);

    public double Level { get; private set; }
    public bool Full => Level >= FullAt;

    /// <summary>Whether serving one more fills it up.</summary>
    public bool FullNext => Level + PerGuest >= FullAt;

    public void Serve()
    {
        Level = Math.Min(100, Level + PerGuest);
        _waited = 0;
    }

    /// <summary>Call often.</summary>
    /// <param name="waiting">Whether someone wants their order.</param>
    public void Tick(double seconds, bool waiting)
    {
        _waited = waiting ? _waited + seconds : 0;
        if (_waited > Patience) Level = Math.Max(0, Level - LostPerSecond * seconds);
    }

    /// <summary>How many of the people who aren't buying have come.</summary>
    public static int Crowd(double level, int all) => (int)Math.Clamp(Math.Ceiling(all * level / 75), 0, all);

    /// <summary>How many of those there are dancing.</summary>
    public static int Dancers(double level, int people) => (int)Math.Clamp(Math.Round(people * (level - 10) / 75), 0, people);

    /// <summary>From 0 to 1.</summary>
    public static float Volume(double level) => (float)Math.Clamp(0.3 + 0.7 * level / 85, 0, 1);
}

/// <summary>A place on the ground, in metres from the middle of the party.</summary>
public readonly record struct Tile(float X, float Z)
{
    public float FromMiddle => MathF.Sqrt(X * X + Z * Z);
    public float To(Tile other) => MathF.Sqrt((X - other.X) * (X - other.X) + (Z - other.Z) * (Z - other.Z));
}

/// <summary>Where everyone stands at a party.</summary>
public sealed record Floor(IReadOnlyList<Tile> Guests, IReadOnlyList<Tile> Crowd, Tile Speaker)
{
    /// <summary>Fewer free places than this is too small for a party.</summary>
    public const int Enough = 22;

    private static readonly float[] Apart = { 1.8f, 1.6f, 1.1f }; // as much as there's room for
    private const float SpeakerFrom = 3.3f, SpeakerRoom = 1.6f;

    /// <param name="free">Where someone could stand, on a grid.</param>
    /// <returns>Null if there isn't enough room.</returns>
    public static Floor? Plan(IEnumerable<(float X, float Z)> free, Random rng, int guests, int crowd)
    {
        var tiles = free.Select(f => new Tile(f.X, f.Z)).ToList();
        if (tiles.Count < Enough) return null;
        var speaker = tiles.OrderBy(t => t.FromMiddle >= SpeakerFrom ? t.FromMiddle : 100 - t.FromMiddle).First();
        // From the middle out, with some luck in it, so people don't stand in rows.
        var order = tiles.Where(t => t.To(speaker) >= SpeakerRoom).Select(t => (Tile: t, At: t.FromMiddle + rng.NextDouble())).OrderBy(t => t.At).Select(t => t.Tile).ToList();
        foreach (float apart in Apart)
        {
            var taken = new List<Tile>();
            foreach (var tile in order)
                if (taken.Count < guests + crowd && taken.All(t => t.To(tile) >= apart)) taken.Add(tile);
            if (taken.Count < guests + crowd) continue;
            var middleFirst = taken.OrderBy(t => t.FromMiddle).ToList();
            return new Floor(middleFirst.Take(guests).ToList(), middleFirst.Skip(guests).ToList(), speaker);
        }
        return null;
    }
}
