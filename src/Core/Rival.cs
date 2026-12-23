using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>What's kept in the save. Times are total in-game minutes. From moves to the next evening when he gets away. Lost: when each regular he won over comes back.</summary>
public sealed record RivalState
{
    public string Id { get; init; } = "";
    public string? Customer { get; init; }
    public string Spot { get; init; } = "";
    public int From { get; init; }
    public int Until { get; init; }
    public int FreeAt { get; init; }
    public bool Test { get; init; }
    public Dictionary<string, int> Lost { get; init; } = new();
}

/// <summary>Another dealer who's after one of the regulars. Only the host's game changes it.</summary>
public sealed class Rival
{
    // Gone by 9pm, when the curfew starts.
    private const int Opens = 16 * 60, Closes = 21 * 60, TooLateToday = 18 * 60, TestLasts = 240, QuietDays = 7, LostDays = 6;

    private RivalState? _real; // while a test one is about

    public Rival(RivalState? saved = null)
    {
        var s = saved ?? new RivalState();
        var lost = (s.Lost ?? new()).Where(l => IsRegular(l.Key)).ToDictionary(l => l.Key, l => l.Value);
        State = IsRegular(s.Customer) && !string.IsNullOrEmpty(s.Id) && !string.IsNullOrEmpty(s.Spot) ? s with { Lost = lost } : new RivalState { FreeAt = s.FreeAt, Lost = lost };
    }

    public RivalState State { get; private set; }
    /// <summary>What belongs in the save. A test never does.</summary>
    public RivalState Saved => _real ?? State;
    public bool Test => State.Test;
    public bool Going => State.Customer != null;
    public string? Customer => State.Customer;

    /// <param name="around">The regulars who've bought something and are still around.</param>
    public bool Fancy(Random rng, int now, IReadOnlyCollection<string> around) => !Going && around.Count >= 2 && now >= State.FreeAt && rng.Next(4) == 0;

    /// <summary>For two evenings, from today if it isn't late. A test starts now.</summary>
    public bool Start(string customer, string teller, string spot, int now, bool test = false)
    {
        if (test) { EndTest(); _real = State; }
        else if (Going) return false;
        int first = (now / OrderBook.Day + (now % OrderBook.Day < TooLateToday ? 0 : 1)) * OrderBook.Day;
        State = new RivalState
        {
            Id = Guid.NewGuid().ToString("N")[..8], Customer = customer, Spot = spot, Test = test,
            From = test ? now : first + Opens, Until = test ? now + TestLasts : first + OrderBook.Day + Closes, FreeAt = State.FreeAt, Lost = State.Lost
        };
        return true;
    }

    /// <summary>Whether he should be at his corner now.</summary>
    public bool Selling(int now) => Going && Sells(now, State.From, State.Until, State.Test);

    internal static bool Sells(int now, int from, int until, bool test) => now >= from && now < until && (test || now % OrderBook.Day is >= Opens and < Closes);

    /// <summary>He's had enough. Gives the customer back.</summary>
    public string? Scare(int now) => End(now, false);

    /// <summary>He got away. True if he'll be back tomorrow, false if that was the last chance.</summary>
    public bool Slip(int now)
    {
        if (!Going) return false;
        int next = (now / OrderBook.Day + 1) * OrderBook.Day + Opens;
        if (State.Test || next >= State.Until) { End(now, true); return false; }
        State = State with { From = next };
        return true;
    }

    /// <summary>Call often. Says once who he took, if nobody stopped him in time.</summary>
    public string? PassTime(int now) => Going && now >= State.Until ? End(now, true) : null;

    /// <summary>While orders are paused, the last evening moves on. True when it does.</summary>
    public bool Hold(int now)
    {
        if (!Going || State.Test || now < State.Until) return false;
        int day = (now / OrderBook.Day + 1) * OrderBook.Day;
        State = State with { From = day + Opens, Until = day + Closes };
        return true;
    }

    /// <summary>Those he took who are fed up with him. Says so once.</summary>
    public string[] CameBack(int now)
    {
        var back = State.Lost.Where(l => now >= l.Value).Select(l => l.Key).ToArray();
        foreach (var id in back) State.Lost.Remove(id);
        return back;
    }

    /// <summary>Regulars who aren't ordering because of him.</summary>
    public string[] Away(int now) => State.Lost.Where(l => now < l.Value).Select(l => l.Key).Concat(Customer is { } c ? new[] { c } : Array.Empty<string>()).Distinct().ToArray();

    /// <summary>Back to how things really are.</summary>
    public void EndTest()
    {
        if (_real == null) return;
        State = _real;
        _real = null;
    }

    private string? End(int now, bool lost)
    {
        if (Customer is not { } customer) return null;
        if (State.Test) { EndTest(); return customer; }
        var gone = new Dictionary<string, int>(State.Lost);
        if (lost) gone[customer] = now + LostDays * OrderBook.Day;
        State = new RivalState { FreeAt = now + QuietDays * OrderBook.Day, Lost = gone };
        return customer;
    }

    private static bool IsRegular(string? id) => id != null && Voices.Regulars.Any(v => v.Id == id);
}

public enum Flight { Going, Caught, GotAway }

/// <summary>Running after him. He gives up once someone's been close for a few seconds, and much sooner with one on each side.</summary>
public sealed class Chase
{
    private const float Close = 4.5f, TooFar = 55f;
    private const double Lasts = 80;
    private double _time;

    /// <summary>From 1 down to 0.</summary>
    public double Nerve { get; private set; } = 1;

    /// <param name="metres">How far each player who's still on their feet is from him.</param>
    /// <param name="down">He's been knocked out.</param>
    public Flight Tick(double seconds, IReadOnlyCollection<float> metres, bool down)
    {
        if (down) return Flight.Caught;
        _time += seconds;
        int close = metres.Count(m => m <= Close);
        Nerve = Math.Min(1, Nerve - seconds * (close == 0 ? 0 : close == 1 ? 0.3 : 0.9));
        if (Nerve <= 0) return Flight.Caught;
        return metres.Count == 0 || metres.Min() > TooFar || _time > Lasts ? Flight.GotAway : Flight.Going;
    }
}

/// <summary>What both players may know about him.</summary>
/// <param name="Running">He's been told to go and is making a run for it.</param>
/// <param name="Over">How the last one ended: its id, and scared, slipped or lost, and the customer.</param>
/// <param name="Cash">What he left behind, for each player.</param>
public sealed record SharedRival(string Id, string Customer, string Spot, int From, int Until, bool Test, bool Running, string Over, int Cash)
{
    public static SharedRival Of(Rival rival, bool running = false, string over = "", int cash = 0) => rival is { Going: true, State: var s }
        ? new(s.Id, s.Customer!, s.Spot, s.From, s.Until, s.Test, running, over, cash) : new("-", "", "", 0, 0, false, false, over, cash);

    public bool Going => Customer != "";
    public bool Selling(int now) => Going && Rival.Sells(now, From, Until, Test);
}
