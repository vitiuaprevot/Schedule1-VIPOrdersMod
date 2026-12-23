using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>A fake meetup, to see who else turns up. Times are total in-game minutes.</summary>
public sealed record Bait(string Id, string Contact, string Spot, int From, int Until, bool AnyTime = false);

/// <summary>
/// What's kept in the save. Who: the rat, if there is one. Orders: how many came in since they started. Agent: the last rat the crew turned.
/// Calm: how many more orders have fewer cops. Gone: when each regular who was cut off comes back.
/// </summary>
public sealed record RatState
{
    public string? Who { get; init; }
    public bool Suspected { get; init; }
    public int Orders { get; init; }
    public bool Caught { get; init; }
    public string? Agent { get; init; }
    public int Calm { get; init; }
    public int FreeAt { get; init; }
    public Dictionary<string, int> Gone { get; init; } = new();
    public Bait? Bait { get; init; }
}

/// <summary>One of the regulars may be talking to the police. Only the host knows who.</summary>
public sealed class Rat
{
    // Over by 9pm, when the curfew starts. After that the police stop anyone who's watching.
    private const int Opens = 18 * 60, Closes = 21 * 60, TooLateToday = 17 * 60, TestLasts = 180;
    private const int QuietDays = 10, GoneDays = 14, TurnedOrders = 6, CutOffOrders = 3;

    private RatState? _real; // while a test rat is about

    /// <param name="bought">The regulars who've bought something, if known. Anyone else can't be the rat: before 0.12, test ones were saved too.</param>
    public Rat(RatState? saved = null, IReadOnlyCollection<string>? bought = null)
    {
        var s = saved ?? new RatState();
        bool real = IsRegular(s.Who) && bought?.Contains(s.Who!) != false;
        State = s with
        {
            Who = real ? s.Who : null,
            Suspected = real && s.Suspected,
            Caught = real && s.Caught,
            Agent = IsRegular(s.Agent) ? s.Agent : null,
            Calm = Math.Clamp(s.Calm, 0, TurnedOrders),
            Gone = (s.Gone ?? new()).Where(g => IsRegular(g.Key)).ToDictionary(g => g.Key, g => g.Value),
            Bait = real && s.Bait is { Id: not null, Spot: not null } bait && IsRegular(bait.Contact) ? bait : null
        };
    }

    public RatState State { get; private set; }
    /// <summary>What belongs in the save. A test never does.</summary>
    public RatState Saved => _real ?? State;

    /// <summary>Whether the rat came from a test key.</summary>
    public bool Test => _real != null;

    public string? Who => State.Who;
    public bool Suspected => State.Suspected;
    public bool Caught => State.Caught;
    public Bait? Bait => State.Bait;

    /// <summary>How many times as likely a cop is.</summary>
    public double Cops => Saved.Calm > 0 ? 0.25 : Saved.Who != null ? 1.5 : 1;

    /// <summary>Only the rat brings police to a fake meetup.</summary>
    public bool PoliceCome => Bait != null && Bait.Contact == Who;

    /// <param name="known">The regulars who've bought something.</param>
    public void MaybeStart(Random rng, int now, IReadOnlyCollection<string> known)
    {
        var around = Around(known, now);
        if (Who != null || State.Calm > 0 || now < State.FreeAt || around.Count < 2 || rng.Next(2) == 0) return;
        var who = State.Agent is { } agent && around.Contains(agent) && rng.Next(2) == 0 ? agent : around[rng.Next(around.Count)];
        State = State with { Who = who, Orders = 0, Suspected = false, Caught = false, Agent = null };
    }

    /// <summary>For the test key: this one, straight away.</summary>
    public void Plant(string who)
    {
        _real ??= State;
        State = new RatState { Who = who, Suspected = true, Gone = _real.Gone };
    }

    /// <summary>Back to how things really are.</summary>
    public void EndTest()
    {
        if (_real == null) return;
        State = _real;
        _real = null;
    }

    /// <summary>Counts an order coming in.</summary>
    public void Ordered() => State = State with { Calm = Math.Max(0, State.Calm - 1), Orders = Who == null ? 0 : State.Orders + 1 };

    public bool GetsTail(Random rng, string contact) => contact == Who && !Caught ? rng.Next(2) == 0 : Clients.GetsTail(rng);

    /// <summary>Who says something, and who they blame. The first time after two orders or any trouble, then after every trouble.</summary>
    public (string Teller, string Suspect)? Gossip(Random rng, IReadOnlyCollection<string> known, bool trouble)
    {
        if (Who == null || Caught || !(trouble || !Suspected && State.Orders >= 2)) return null;
        var all = Around(known, int.MinValue);
        if (all.Count < 2 || !all.Contains(Who)) return null;
        State = State with { Suspected = true };
        var teller = all[rng.Next(all.Count)];
        var innocent = all.Where(id => id != Who && id != teller).ToList();
        bool right = teller != Who && (innocent.Count == 0 || rng.NextDouble() < 0.6);
        return (teller, right ? Who : innocent[rng.Next(innocent.Count)]);
    }

    public bool CanBait(string contact, IReadOnlyCollection<string> known) => Suspected && !Caught && Bait == null && known.Contains(contact) && !State.Gone.ContainsKey(contact);

    /// <summary>Tonight, or tomorrow if it's late. A test starts now.</summary>
    public bool SetBait(string contact, string spot, int now, IReadOnlyCollection<string> known, bool test = false)
    {
        if (!CanBait(contact, known)) return false;
        int night = (now / OrderBook.Day + (now % OrderBook.Day < TooLateToday ? 0 : 1)) * OrderBook.Day;
        var (from, until) = test ? (now, now + TestLasts) : (night + Opens, night + Closes);
        State = State with { Bait = new Bait(Guid.NewGuid().ToString("N")[..8], contact, spot, from, until, test) };
        return true;
    }

    /// <summary>Whether the suspect should be at the fake meetup now.</summary>
    public bool Waiting(int now) => Bait is { } b && now >= b.From && now < b.Until;

    /// <summary>Call often. Gives the fake meetup back once, when it's over and nobody was caught.</summary>
    public Bait? PassTime(int now)
    {
        foreach (var back in State.Gone.Where(g => now >= g.Value).Select(g => g.Key).ToList()) State.Gone.Remove(back);
        if (Bait is not { } bait || now < bait.Until) return null;
        DropBait();
        return bait;
    }

    public void DropBait() => State = State with { Bait = null };

    /// <summary>A player pointed out an officer hiding at the fake meetup.</summary>
    public bool Catch(int now)
    {
        if (!PoliceCome || !Waiting(now)) return false;
        State = State with { Caught = true, Bait = null };
        return true;
    }

    /// <summary>What happens to a caught rat. Null if there isn't one, or it's been decided.</summary>
    public string? Decide(Word word, int now)
    {
        if (!Caught || Who is not { } who || word is not (Word.Turn or Word.CutOff)) return null;
        if (Test) { EndTest(); return who; }
        var gone = new Dictionary<string, int>(State.Gone);
        if (word == Word.CutOff) gone[who] = now + GoneDays * OrderBook.Day;
        State = new RatState
        {
            Agent = word == Word.Turn ? who : null,
            Calm = word == Word.Turn ? TurnedOrders : CutOffOrders,
            FreeAt = now + QuietDays * OrderBook.Day,
            Gone = gone
        };
        return who;
    }

    /// <summary>Regulars who don't order now: cut off, or caught and waiting to hear what happens.</summary>
    public string[] Away(int now) => State.Gone.Where(g => now < g.Value).Select(g => g.Key).Concat(Caught ? new[] { Who! } : Array.Empty<string>()).Distinct().ToArray();

    private List<string> Around(IEnumerable<string> known, int now) =>
        known.Where(id => IsRegular(id) && !(State.Gone.TryGetValue(id, out int back) && now < back)).OrderBy(id => id, StringComparer.Ordinal).ToList();

    private static bool IsRegular(string? id) => id != null && Voices.Regulars.Any(v => v.Id == id);
}

/// <summary>What the other player may know: the fake meetup, and the rat once they're caught.</summary>
public sealed record Stakeout(string Id, string Contact, string Spot, int From, int Until, string Caught, string Over = "")
{
    /// <param name="over">How the last fake meetup ended: its id, and why.</param>
    public static Stakeout Of(Rat rat, string over = "") => new(rat.Bait?.Id ?? "-", rat.Bait?.Contact ?? "", rat.Bait?.Spot ?? "", rat.Bait?.From ?? 0, rat.Bait?.Until ?? 0, rat.Caught ? rat.Who! : "", over);
}
