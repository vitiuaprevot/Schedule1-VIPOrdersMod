using System;

namespace VipOrders.Core;

/// <summary>Why someone wants the crew gone.</summary>
public enum Grudge { Rico, Stash, Client, Rat }

/// <summary>What's kept in the save. Times are total in-game minutes. By is the regular behind it, if it was one.</summary>
public sealed record HitState
{
    public string Id { get; init; } = "";
    public Grudge Why { get; init; }
    public string By { get; init; } = "";
    public int Look { get; init; }
    public int From { get; init; }
    public int Until { get; init; }
    public int Tries { get; init; }
    public int FreeAt { get; init; }
    public bool Test { get; init; }
}

/// <summary>Someone the crew crossed sends a hitman, some evening soon. Only the host's game changes it.</summary>
public sealed class Hit
{
    private const int SmallHours = 4 * 60, Opens = 16 * 60, LatestStart = 20 * 60, Closes = 21 * 60, TestLasts = 600, QuietDays = 5, Evenings = 3;
    private const double Chance = 0.35;

    private HitState? _real; // while a test one is about

    public Hit(HitState? saved = null)
    {
        var s = saved ?? new HitState();
        State = !string.IsNullOrEmpty(s.Id) && Enum.IsDefined(s.Why) && s.Look >= 0 && s.Look < Voices.HitLooks ? s with { Test = false, By = s.By ?? "" } : new HitState { FreeAt = s.FreeAt };
    }

    public HitState State { get; private set; }
    /// <summary>What belongs in the save. A test never does.</summary>
    public HitState Saved => _real ?? State;
    public bool Going => State.Id != "";
    public bool Test => State.Test;

    /// <summary>Someone was crossed. True if they'll send him.</summary>
    /// <param name="by">The regular who was, for a rat.</param>
    public bool Anger(Random rng, int now, Grudge why, string by = "")
    {
        if (Going || now < State.FreeAt || rng.NextDouble() >= Chance) return false;
        int day = now / OrderBook.Day + (now % OrderBook.Day < SmallHours ? 0 : 1);
        State = new HitState { Id = NewId(), Why = why, By = by, Look = rng.Next(Voices.HitLooks), From = day * OrderBook.Day + rng.Next(Opens, LatestStart), Until = day * OrderBook.Day + Closes, FreeAt = State.FreeAt };
        return true;
    }

    /// <summary>One who comes right now.</summary>
    public void StartTest(Random rng, int now)
    {
        EndTest();
        _real = State;
        State = new HitState { Id = NewId(), Why = (Grudge)rng.Next(3), Look = rng.Next(Voices.HitLooks), From = now, Until = now + TestLasts, Test = true };
    }

    public bool Due(int now) => Going && now >= State.From && now < State.Until;

    /// <summary>Call often while he isn't there. True when he missed his evening: he tries the next one, up to three.</summary>
    public bool PassTime(int now)
    {
        if (!Going || now < State.Until) return false;
        if (State.Test) { EndTest(); return true; }
        if (State.Tries + 1 >= Evenings) { Finish(now); return true; }
        int day = now / OrderBook.Day + (now % OrderBook.Day < Opens ? 0 : 1); // they may have slept through his evening
        State = State with { From = day * OrderBook.Day + State.From % OrderBook.Day, Until = day * OrderBook.Day + Closes, Tries = State.Tries + 1 };
        return true;
    }

    public void Finish(int now)
    {
        if (State.Test) EndTest();
        else State = new HitState { FreeAt = now + QuietDays * OrderBook.Day };
    }

    /// <summary>Back to how things really are.</summary>
    public void EndTest()
    {
        if (_real == null) return;
        State = _real;
        _real = null;
    }

    private static string NewId() => Guid.NewGuid().ToString("N")[..8];
}

/// <summary>Lost: he can't see them any more, so he has to find them again.</summary>
public enum HuntStep { None, Lost, Strike, Beaten, Won, Robbed, GaveUp }

/// <summary>Him following someone, and then the fight.</summary>
/// <summary>How badly the one he's fighting is hurt. Their own game keeps this, because it's the only one that knows when they heal.</summary>
public sealed class Hurt
{
    /// <summary>Two more hits would put them out, and alone that means going back to the last save. So he takes their cash instead.</summary>
    private const float Enough = 35f;
    private float _most;

    /// <summary>Call often, from when he strikes. He has to have hit them first.</summary>
    public bool NearlyOut(float health)
    {
        _most = Math.Max(_most, health);
        return health <= Enough && health < _most;
    }
}

public sealed class Hunt
{
    private const float Close = 14f, Keeps = 11f, TooFar = 75f, FightTooFar = 80f;
    private const double StrikesAfter = 30, LosesAfter = 8, FollowsFor = 300, FightsFor = 90;
    private double _time, _near, _far;

    public bool Fighting { get; private set; }
    /// <summary>Someone pointed him out before he struck, so there's no surprise.</summary>
    public bool Found { get; private set; }

    /// <summary>False if it's too late for that, or it was done before.</summary>
    public bool CallOut()
    {
        if (Fighting || Found) return false;
        return Found = true;
    }

    /// <param name="metres">How far he is from the one he's after.</param>
    /// <param name="knockedOut">He is.</param>
    /// <param name="targetDown">They're out, or arrested.</param>
    public HuntStep Tick(double seconds, float metres, bool indoors, bool knockedOut, bool targetDown, bool nearlyOut = false)
    {
        if (knockedOut) return HuntStep.Beaten;
        _time += seconds;
        if (Fighting) return targetDown ? HuntStep.Won : nearlyOut ? HuntStep.Robbed : metres > FightTooFar || _time > FightsFor ? HuntStep.GaveUp : HuntStep.None;
        if (targetDown || _time > FollowsFor) return HuntStep.GaveUp;
        if (!indoors && metres <= Close) _near += seconds;
        if (!indoors && (Found || _near > StrikesAfter && metres <= Close))
        {
            Fighting = true;
            _time = 0;
            return HuntStep.Strike;
        }
        _far = metres > TooFar ? _far + seconds : 0;
        if (_far <= LosesAfter) return HuntStep.None;
        _far = 0;
        return HuntStep.Lost;
    }

    public static Pace Step(float metres) => metres > Keeps ? Pace.Closer : Pace.Stay;
}

/// <summary>What both players' games know about him. The one he's after is only told once it's too late.</summary>
/// <param name="Teller">The regular who heard about it.</param>
/// <param name="Target">The player code of the one he's after.</param>
/// <param name="Over">How the last one ended: its id, then beaten, won or gone, and the one he was after.</param>
public sealed record SharedHit(string Id, Grudge Why, string By, int Look, string Teller, string Target, bool Fighting, bool Found, string Over, int Cash)
{
    public static SharedHit Of(Hit hit, string teller, string target, Hunt? hunt, string over, int cash, string by = "") => hunt == null
        ? new("-", Grudge.Rico, "", 0, "", "", false, false, over, cash)
        : new(hit.State.Id, hit.State.Why, by != "" ? by : hit.State.By, hit.State.Look, teller, target, hunt.Fighting, hunt.Found, over, cash);

    public bool On => Target != "";

    /// <summary>What he gets out of their pocket.</summary>
    public static int Taken(int wants, float cash) => System.Math.Max(0, System.Math.Min(wants, (int)cash));

    /// <summary>Whether this player gets the warning: the other one, or the one he's after when they play alone.</summary>
    public bool Tells(string me, int players) => On && (players < 2 || me != Target);
}
