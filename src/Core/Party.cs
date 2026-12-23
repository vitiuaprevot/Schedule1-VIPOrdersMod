using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

public enum Phase { None, Invited, On }

/// <summary>How a party ended on its own.</summary>
public enum Ending { None, Expired, NoShow, Over, Done }

public sealed record Guest(string Contact, string[] Wanted, string[] Banned, int Amount, int Pay, bool Served = false);

/// <summary>What's kept in the save. Times are total in-game minutes. On means the crew said yes, not that it has started.</summary>
public sealed record PartyState
{
    public Phase Phase { get; init; }
    public string Id { get; init; } = "";
    public string Host { get; init; } = "";
    public string Spot { get; init; } = "";
    public Guest[] Guests { get; init; } = Array.Empty<Guest>();

    /// <summary>More people who want to buy, if the party gets good enough.</summary>
    public Guest[] Extras { get; init; } = Array.Empty<Guest>();
    public int InvitedAt { get; init; }
    public int From { get; init; }
    public int Until { get; init; }
    public bool Test { get; init; }
    public int NextAt { get; init; }
}

/// <summary>A regular's party: everyone wants something else, one at a time. Only the host's game changes it.</summary>
public sealed class Party
{
    // Over by 9pm, when the curfew starts. A game minute is a real second.
    private const int Opens = 17 * 60, Closes = 21 * 60, TestLasts = 240, DaysBetween = 7;
    public const int FewestGuests = 3, MostGuests = 4;

    private readonly Dictionary<string, HandoverResult> _answered = new();

    public Party(PartyState? saved = null)
    {
        var s = saved ?? new PartyState();
        bool usable = s.Phase is Phase.Invited or Phase.On && !string.IsNullOrEmpty(s.Id) && !string.IsNullOrEmpty(s.Spot) && IsRegular(s.Host)
            && s.Guests is { Length: > 0 } && s.Guests.All(g => g is { Wanted: not null, Banned: not null } && (IsRegular(g.Contact) || IsCrowd(g.Contact))) && s.Guests.Any(g => !g.Served);
        State = usable ? s with { Extras = s.Extras?.Where(g => g is { Wanted: not null, Banned: not null } && IsCrowd(g.Contact)).ToArray() ?? Array.Empty<Guest>() } : new PartyState { NextAt = s.NextAt };
    }

    public PartyState State { get; private set; }
    public string Id => State.Id;
    public bool Going => State.Phase != Phase.None;
    public int Served => State.Guests.Count(g => g.Served);

    /// <summary>Whether everyone who was invited got their order.</summary>
    public bool AllServed => State.Guests.Where(g => IsRegular(g.Contact)).All(g => g.Served);

    /// <summary>Whether it's gone so well that others want to buy too.</summary>
    public bool Finale => State.Guests.Any(g => IsCrowd(g.Contact));

    /// <summary>Who wants their order now, or null.</summary>
    public string? Up { get; private set; }

    /// <summary>Whether someone feels like throwing a party instead of ordering.</summary>
    /// <param name="around">The regulars who could come.</param>
    public bool Fancy(Random rng, int now, IReadOnlyCollection<string> around) =>
        !Going && around.Count >= FewestGuests && now >= State.NextAt && rng.Next(4) == 0;

    /// <summary>For the next evening. A test starts now.</summary>
    public bool Invite(string host, string spot, Guest[] guests, int now, bool test, Guest[]? extras = null)
    {
        if (Going) return false;
        int tomorrow = (now / OrderBook.Day + 1) * OrderBook.Day;
        State = new PartyState
        {
            Phase = Phase.Invited, Id = Guid.NewGuid().ToString("N")[..8], Host = host, Spot = spot, Guests = guests, Extras = extras ?? Array.Empty<Guest>(), InvitedAt = now,
            From = test ? now : tomorrow + Opens, Until = test ? now + TestLasts : tomorrow + Closes, Test = test, NextAt = State.NextAt
        };
        if (test) State = State with { Phase = Phase.On };
        Up = null;
        return true;
    }

    /// <summary>False if it changed nothing.</summary>
    public bool Answer(Word word, int now)
    {
        if (State.Phase != Phase.Invited || now >= State.InvitedAt + OrderBook.OfferLasts || word is not (Word.Cater or Word.Skip)) return false;
        if (word == Word.Skip) End(now);
        else State = State with { Phase = Phase.On };
        return true;
    }

    /// <summary>Whether the guests should be there now.</summary>
    public bool Open(int now) => State.Phase == Phase.On && now >= State.From && now < State.Until;

    /// <summary>Call often. Says once how it ended.</summary>
    public Ending PassTime(int now)
    {
        var ending = State.Phase switch
        {
            Phase.Invited when now >= State.InvitedAt + OrderBook.OfferLasts => Ending.Expired,
            Phase.On when now >= State.Until => Served == 0 ? Ending.NoShow : AllServed ? Ending.Done : Ending.Over,
            _ => Ending.None
        };
        if (ending != Ending.None) End(now);
        return ending;
    }

    /// <summary>While orders are paused, a party that would end moves to the next evening. True when it does.</summary>
    public bool Hold(int now)
    {
        if (State.Phase != Phase.On || State.Test || now < State.Until) return false;
        int day = (now / OrderBook.Day + 1) * OrderBook.Day;
        State = State with { From = day + Opens, Until = day + Closes };
        Up = null;
        return true;
    }

    /// <summary>The next guest wants something. Null if someone's still waiting, or it isn't on.</summary>
    /// <param name="here">Whether someone's there yet.</param>
    public string? CallUp(Random rng, int now, Func<string, bool>? here = null)
    {
        if (!Open(now) || Up != null) return null;
        var hungry = State.Guests.Where(g => !g.Served && here?.Invoke(g.Contact) != false).ToList();
        return Up = hungry.Count == 0 ? null : hungry[rng.Next(hungry.Count)].Contact;
    }

    /// <param name="hot">Whether others want to buy too, once everyone who was invited is served.</param>
    public HandoverResult HandOver(HandoverRequest request, int now, Func<string, IReadOnlyCollection<string>?> effectsOf, bool hot = false)
    {
        if (_answered.TryGetValue(request.RequestId, out var earlier)) return earlier;
        var guest = State.Guests.FirstOrDefault(g => g.Contact == request.Contact && !g.Served);
        if (!Open(now) || request.OrderId != Id || guest == null || Up != guest.Contact || request.Units != guest.Amount || request.Products.Length == 0
            || !request.Products.All(p => OrderBook.Suits(guest.Wanted, guest.Banned, effectsOf(p))))
            return _answered[request.RequestId] = new HandoverResult(request.RequestId, request.Seller, Outcome.Refused, 0, 0);
        State = State with { Guests = State.Guests.Select(g => g == guest ? g with { Served = true } : g).ToArray() };
        Up = null;
        int pay = guest.Pay;
        if (State.Guests.All(g => g.Served))
        {
            bool finale = Finale;
            pay += (int)Math.Round(State.Guests.Where(g => !finale || IsCrowd(g.Contact)).Sum(g => g.Pay) / 40.0) * 10;
            if (hot && !finale && State.Extras.Length > 0) State = State with { Guests = State.Guests.Concat(State.Extras).ToArray() };
            else End(now);
        }
        return _answered[request.RequestId] = new HandoverResult(request.RequestId, request.Seller, Outcome.Paid, guest.Amount, pay);
    }

    /// <summary>The police got in.</summary>
    public bool Raid(int now)
    {
        if (!Open(now)) return false;
        End(now);
        return true;
    }

    /// <summary>Makes room for the next test. False if there's no test party going.</summary>
    public bool DropTest(int now)
    {
        if (!Going || !State.Test) return false;
        End(now);
        return true;
    }

    /// <summary>How many officers come by.</summary>
    /// <param name="cops">See <see cref="Rat.Cops"/>.</param>
    public static int Visits(double cops, bool ratIsHere) => cops < 1 ? 1 : ratIsHere ? 3 : 2;

    private void End(int now)
    {
        // The guests stay readable, for who to thank.
        State = State with { Phase = Phase.None, NextAt = State.Test ? State.NextAt : now + DaysBetween * OrderBook.Day };
        Up = null;
    }

    internal static bool IsCrowd(string? id) => id != null && Voices.Crowd.Any(v => v.Id == id);
    private static bool IsRegular(string? id) => id != null && Voices.Regulars.Any(v => v.Id == id);
}

/// <summary>What the officer at the door does now.</summary>
public enum Knock { None, Send, Raid, GiveUp }

/// <summary>Officers coming to a party, one after the other. Times are real seconds.</summary>
public sealed class Door
{
    private const float GetsIn = 10f, Lost = 60f;
    private const int Soonest = 12, Latest = 23;

    private readonly Random _rng;
    private int _left;
    private float _nextAt, _sentAt;

    public Door(int visits, Random rng, float now)
    {
        (_rng, _left) = (rng, visits);
        Plan(now);
    }

    /// <summary>Whether one is on his way.</summary>
    public bool Coming { get; private set; }

    /// <param name="metres">How far he still is, or null without one.</param>
    public Knock Tick(float now, float? metres)
    {
        if (!Coming) return _left > 0 && now >= _nextAt ? Knock.Send : Knock.None;
        if (metres is { } far && far <= GetsIn) return Knock.Raid;
        if (metres != null && now < _sentAt + Lost) return Knock.None;
        Leave(now);
        return Knock.GiveUp;
    }

    /// <summary>He's really on his way.</summary>
    public void Sent(float now) => (Coming, _sentAt) = (true, now);

    /// <summary>There was nobody to send.</summary>
    public void Skip(float now) => Leave(now);

    /// <summary>A player pointed him out.</summary>
    public bool CallOut(float now)
    {
        if (!Coming) return false;
        Leave(now);
        return true;
    }

    private void Leave(float now)
    {
        Coming = false;
        _left--;
        Plan(now);
    }

    private void Plan(float now) => _nextAt = now + _rng.Next(Soonest, Latest);
}

/// <summary>What both players may know about the party.</summary>
/// <param name="Calls">How many officers were called out.</param>
/// <param name="Raid">Where the police just got in, or empty.</param>
/// <param name="Hype">See <see cref="Core.Hype"/>.</param>
/// <param name="Show">Where the music and lights are on, or empty. They stay on for a while after a good party.</param>
public sealed record SharedParty(string Id, Phase Phase, string Host, string Spot, int From, int Until, string Up, int Calls, string Raid, Guest[] Guests, int Hype = 0, string Show = "")
{
    public bool On => Phase == Phase.On;

    public static SharedParty Of(Party party, int calls, string raid, int hype = 0, string show = "") => party is { Going: true, State: var s }
        ? new(s.Id, s.Phase, s.Host, s.Spot, s.From, s.Until, party.Up ?? "", calls, raid, s.Guests, hype, show)
        : new("-", Phase.None, "", "", 0, 0, "", calls, raid, Array.Empty<Guest>(), hype, show);

    public bool Open(int now) => On && now >= From && now < Until;

    /// <summary>What the guest who's up wants, as an order.</summary>
    public SharedOrder? Order() => On && Guests.FirstOrDefault(g => g.Contact == Up && !g.Served) is { } guest
        ? new SharedOrder(Id, Stage.Open, guest.Contact, guest.Wanted, guest.Banned, guest.Amount, guest.Pay, Spot, Until) : null;
}
