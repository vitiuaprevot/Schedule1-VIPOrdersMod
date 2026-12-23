using System;
using System.Collections.Generic;

namespace VipOrders.Core;

public sealed record Level(int Number, int Wanted, int Banned, int Amount, int Days, double Pay);

public static class Levels
{
    public static readonly IReadOnlyList<Level> All = new[]
    {
        new Level(1, 1, 0, 5, 3, 1.5),
        new Level(2, 2, 0, 10, 3, 1.6),
        new Level(3, 2, 1, 10, 2, 1.8),
        new Level(4, 3, 1, 15, 2, 2.0),
        new Level(5, 3, 2, 20, 2, 2.5)
    };

    public static Level Get(int number) => All[Math.Clamp(number, 1, All.Count) - 1];
}

/// <summary>The crew's level, and how many orders they've finished on it.</summary>
public sealed record Progress(int Level, int Finished)
{
    private const int ToLevelUp = 2;

    public static readonly Progress Start = new(1, 0);

    public Progress Finish() =>
        Finished + 1 < ToLevelUp ? this with { Finished = Finished + 1 } : new Progress(Levels.Get(Level + 1).Number, 0);

    public Progress Miss() => new(Levels.Get(Level - 1).Number, 0);
}
