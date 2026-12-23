using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>What's kept in the save. Times are total in-game minutes. On means the crew said yes, not that the stash is there yet.</summary>
public sealed record HeistState
{
    public Phase Phase { get; init; }
    public string Id { get; init; } = "";
    public string Teller { get; init; } = "";
    public string Spot { get; init; } = "";
    public string Product { get; init; } = "";
    public int Jars { get; init; }
    public int Cash { get; init; }
    public int InvitedAt { get; init; }
    public int From { get; init; }
    public int Until { get; init; }
    public bool Test { get; init; }
    public int NextAt { get; init; }
}

public enum HeistEnd { None, Expired, TooLate }

/// <summary>A gang's stash that a regular knows about. Only the host's game changes it.</summary>
public sealed class Heist
{
    // Over by 9pm, when the curfew starts.
    private const int Opens = 17 * 60, Closes = 21 * 60, TooLateToday = 14 * 60, TestLasts = 240, DaysBetween = 6;

    public Heist(HeistState? saved = null)
    {
        var s = saved ?? new HeistState();
        bool usable = s.Phase is Phase.Invited or Phase.On && !string.IsNullOrEmpty(s.Id) && !string.IsNullOrEmpty(s.Spot) && !string.IsNullOrEmpty(s.Product) && Voices.Regulars.Any(v => v.Id == s.Teller);
        State = usable ? s : new HeistState { NextAt = s.NextAt };
    }

    public HeistState State { get; private set; }
    /// <summary>What belongs in the save. A test never does.</summary>
    public HeistState Saved => State.Test ? new HeistState { NextAt = State.NextAt } : State;
    public string Id => State.Id;
    public bool Going => State.Phase != Phase.None;

    /// <param name="around">The regulars who've bought something and are still around.</param>
    public bool Fancy(Random rng, int now, IReadOnlyCollection<string> around) => !Going && around.Count > 0 && now >= State.NextAt && rng.Next(5) == 0;

    /// <summary>For this evening, or the next one if it's late. A test starts now, without asking.</summary>
    public bool Offer(string teller, string spot, string product, int jars, int cash, int now, bool test = false)
    {
        if (Going) return false;
        int night = (now / OrderBook.Day + (now % OrderBook.Day < TooLateToday ? 0 : 1)) * OrderBook.Day;
        State = new HeistState
        {
            Phase = test ? Phase.On : Phase.Invited, Id = Guid.NewGuid().ToString("N")[..8], Teller = teller, Spot = spot, Product = product, Jars = jars, Cash = cash,
            InvitedAt = now, From = test ? now : night + Opens, Until = test ? now + TestLasts : night + Closes, Test = test, NextAt = State.NextAt
        };
        return true;
    }

    // No use saying yes once it's there already and the evening's going by.
    private bool Stale(int now) => now >= Math.Min(State.InvitedAt + OrderBook.OfferLasts, State.From);

    /// <summary>False if it changed nothing.</summary>
    public bool Answer(Word word, int now)
    {
        if (State.Phase != Phase.Invited || Stale(now) || word is not (Word.Rob or Word.LeaveIt)) return false;
        if (word == Word.LeaveIt) End(now);
        else State = State with { Phase = Phase.On };
        return true;
    }

    /// <summary>Whether the stash and its guards should be there now.</summary>
    public bool Open(int now) => State.Phase == Phase.On && now >= State.From && now < State.Until;

    /// <summary>Call often. Says once how it ended.</summary>
    /// <param name="busy">Someone's in the middle of it, so it isn't over yet.</param>
    public HeistEnd PassTime(int now, bool busy)
    {
        var end = State.Phase switch
        {
            Phase.Invited when Stale(now) => HeistEnd.Expired,
            Phase.On when now >= State.Until && !busy => HeistEnd.TooLate,
            _ => HeistEnd.None
        };
        if (end != HeistEnd.None) End(now);
        return end;
    }

    /// <summary>While orders are paused, one that would end moves to the next evening. True when it does.</summary>
    public bool Hold(int now)
    {
        if (State.Phase != Phase.On || State.Test || now < State.Until) return false;
        int day = (now / OrderBook.Day + 1) * OrderBook.Day;
        State = State with { From = day + Opens, Until = day + Closes };
        return true;
    }

    /// <summary>Somebody got away with it, or lost it.</summary>
    public bool Finish(int now)
    {
        if (State.Phase != Phase.On) return false;
        End(now);
        return true;
    }

    /// <summary>Makes room for the next test. False if there's no test going.</summary>
    public bool DropTest(int now) => Going && State.Test && Finish(now);

    // What was in it stays readable.
    private void End(int now) => State = State with { Phase = Phase.None, NextAt = State.Test ? State.NextAt : now + DaysBetween * OrderBook.Day };
}

/// <summary>One player near the stash.</summary>
/// <param name="Metres">From the stash.</param>
/// <param name="Seen">A guard is looking right at them.</param>
/// <param name="Down">Knocked out, arrested or dead.</param>
/// <param name="Guard">How far the nearest guard who's still standing is.</param>
public readonly record struct Thief(string Code, float Metres, bool Seen, bool Down, float Guard);

public enum Step { None, Spotted, Calm, Taken, Away, Lost }

/// <summary>The robbery itself.</summary>
public sealed class BreakIn
{
    private const float Reach = 2.5f, Watching = 40f, Clear = 60f, Shaken = 25f, Gone = 70f;
    private const double Alone = 13, Together = Alone / 2, Notice = 1.3, Forget = 2.5, Patience = 10, GiveUp = 100;
    private double _quiet, _ran;

    /// <summary>From 0 to 1.</summary>
    public double Progress { get; private set; }
    /// <summary>From 0 to 1, when they raise the alarm.</summary>
    public double Suspicion { get; private set; }
    public bool Alarmed { get; private set; }
    /// <summary>Who has the bag.</summary>
    public string? Carrier { get; private set; }

    /// <param name="guards">How many are still standing.</param>
    /// <param name="fight">Someone went for a guard.</param>
    public Step Tick(double seconds, IReadOnlyCollection<Thief> thieves, int guards, bool fight = false)
    {
        if (Carrier != null) return Run(seconds, thieves, guards);
        Suspicion = thieves.Any(t => t.Seen && !t.Down) ? Math.Min(1, Suspicion + seconds / Notice) : Math.Max(0, Suspicion - seconds / Forget);
        if (fight) Suspicion = 1;
        var step = Step.None;
        if (!Alarmed && Suspicion >= 1 && guards > 0) (Alarmed, step) = (true, Step.Spotted);
        _quiet = Alarmed && thieves.All(t => t.Metres > Gone) ? _quiet + seconds : 0;
        if (_quiet >= Patience)
        {
            (Alarmed, Suspicion, _quiet) = (false, 0, 0);
            step = Step.Calm;
        }
        var grabber = thieves.Where(t => !t.Down && t.Metres <= Reach).OrderBy(t => t.Metres).Select(t => t.Code).FirstOrDefault();
        if (grabber == null) return step;
        Progress += seconds / (HasLookout(thieves, grabber) ? Together : Alone);
        if (Progress < 1) return step;
        (Progress, Carrier, Alarmed) = (1, grabber, true);
        return Step.Taken;
    }

    /// <summary>Whether someone else is keeping watch, close by but not standing there too.</summary>
    public static bool HasLookout(IEnumerable<Thief> thieves, string grabber) => thieves.Any(t => t.Code != grabber && !t.Down && t.Metres is > Reach and <= Watching);

    private Step Run(double seconds, IReadOnlyCollection<Thief> thieves, int guards)
    {
        var bag = thieves.Where(t => t.Code == Carrier).Select(t => (Thief?)t).FirstOrDefault();
        if (bag is not { Down: false } carrier) return Step.Lost;
        _ran += seconds;
        return guards == 0 || _ran >= GiveUp || carrier.Metres > Clear && carrier.Guard > Shaken ? Step.Away : Step.None;
    }

    /// <summary>Whether a guard notices someone in plain view.</summary>
    /// <param name="degrees">How far they are from straight ahead of him.</param>
    public static bool Sees(float metres, float degrees, bool crouched) => crouched ? metres <= 7f && degrees <= 50f : metres <= 2f || metres <= 15f && degrees <= 60f;
}

/// <summary>What both players may know about the stash.</summary>
/// <param name="Progress">How far along, in percent.</param>
/// <param name="Carrier">The player with the bag, or empty.</param>
/// <param name="Over">How the last one ended: its id, then won, lost or gone, then who had the bag.</param>
public sealed record SharedHeist(string Id, Phase Phase, string Teller, string Spot, int From, int Until, int Progress, bool Alarm, string Carrier, string Over, string Product, int Jars, int Cash)
{
    public static SharedHeist Of(Heist heist, int progress = 0, bool alarm = false, string carrier = "", string over = "")
    {
        var s = heist.State;
        return heist.Going ? new(s.Id, s.Phase, s.Teller, s.Spot, s.From, s.Until, progress, alarm, carrier, over, s.Product, s.Jars, s.Cash)
            : new("-", Phase.None, "", "", 0, 0, 0, false, "", over, s.Product, s.Jars, s.Cash);
    }

    public bool On => Phase == Phase.On;
    public bool Open(int now) => On && now >= From && (now < Until || Carrier != "");
}
