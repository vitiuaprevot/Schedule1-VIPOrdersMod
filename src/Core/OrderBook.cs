using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

public enum Stage { None, Offered, Open, Done }
public enum Outcome { Refused, Paid, Busted, Robbed, Returned, Kept }
public enum Change { None, Expired, Missed }

/// <summary>The other client in a two-person job.</summary>
public sealed record Drop(string Contact, string Spot, Kind Kind);

/// <summary>
/// Times are total in-game minutes. Deadline is 0 until accepted. AnyTime is for test orders. Odd: the text sounds off. MovesTo: the client will change the place to this.
/// With a Partner it's a two-person job, and Amount and Pay are for each client. Once one of them is done, it goes on as an ordinary order for the other.
/// BonusUntil: hand over by then for the bonus. HalfPaid: the client who's gone paid up. Haggled: the crew already asked for more. Trapped: the client who's gone was a bad one.
/// </summary>
public sealed record Order(string Id, string Contact, string[] Wanted, string[] Banned, int Amount, int Pay, int Days,
    string Spot, Kind Kind, int OfferedAt, int Deadline, bool AnyTime, bool Odd = false, string? MovesTo = null, bool Asked = false,
    Drop? Partner = null, int BonusUntil = 0, bool HalfPaid = false, bool Haggled = false, bool Trapped = false)
{
    /// <summary>Whether this client is part of the order.</summary>
    public bool Has(string contact) => contact == Contact || contact == Partner?.Contact;

    /// <summary>Every client still waiting, whoever sent the text first.</summary>
    public Drop[] Drops() => Partner == null ? new[] { new Drop(Contact, Spot, Kind) } : new[] { new Drop(Contact, Spot, Kind), Partner };

    /// <summary>The bad client, or null. There's never more than one.</summary>
    public Drop? Trap() => Drops().FirstOrDefault(d => d.Kind != Kind.Real);

    /// <summary>Who texts at the end: a bad client gives themselves away.</summary>
    public string Speaker => Trap()?.Contact ?? Contact;

    /// <summary>What's left once one of a job's two clients is gone.</summary>
    public Order Without(string contact) => Partner is { } other && contact == Contact
        ? this with { Contact = other.Contact, Spot = other.Spot, Kind = other.Kind, Partner = null }
        : this with { Partner = null };
}

public sealed record HandoverRequest(string RequestId, string OrderId, string Seller, int Units, string[] Products, string Contact);
public sealed record HandoverResult(string RequestId, string Seller, Outcome Outcome, int Units, int Pay);

/// <summary>What a player can answer by text.</summary>
public enum Word { Pass, Accept, Ask, CallOff, More, Bait, Turn, CutOff, Cater, Skip, Rob, LeaveIt, Threaten }

/// <summary>What a tapped reply did.</summary>
public enum Answered { Ignored, Accepted, Passed, TooLate, Asked, CalledOff, Raised, Firm, Walked }

/// <summary>The host's record of the current order and the crew's level. Only the host changes it.</summary>
public sealed class OrderBook
{
    public const int Day = 1440, OfferLasts = 720, MeetingStarts = 16 * 60, BonusLasts = 30;

    private readonly Dictionary<string, HandoverResult> _answered = new();
    private readonly Random _rng;

    public OrderBook(Random rng) => _rng = rng;

    public Order? Current { get; private set; }
    public Stage Stage { get; private set; } = Stage.None;
    public Progress Progress { get; private set; } = Progress.Start;

    public History History { get; private set; }

    /// <summary>When the next order may come. 0 means it hasn't been planned yet.</summary>
    public int NextOfferAt { get; private set; }

    public bool Offer(Order order)
    {
        if (Stage is Stage.Offered or Stage.Open) return false;
        Current = order;
        Stage = Stage.Offered;
        if (!order.AnyTime) History = new History(History.Orders + 1, order.Trap() != null, System.Math.Max(0, History.Watched - 1));
        return true;
    }

    public bool Accept(string orderId, int now)
    {
        if (!IsOffered(orderId) || now >= Current!.OfferedAt + OfferLasts) return false;
        // A rush order's text says "midnight tomorrow", so that counts from when it was sent.
        Current = Current with { Deadline = ((Current.Days == 1 ? Current.OfferedAt : now) / Day + Current.Days + 1) * Day };
        Stage = Stage.Open;
        return true;
    }

    public bool Pass(string orderId, int now)
    {
        if (!IsOffered(orderId)) return false;
        End(now);
        return true;
    }

    /// <summary>Makes room for the next test. False if there's no test order going.</summary>
    public bool DropTest(int now)
    {
        if (Stage is not (Stage.Offered or Stage.Open) || !Current!.AnyTime) return false;
        End(now);
        return true;
    }

    /// <summary>Call often. Ends an order whose time is up, and says so once.</summary>
    public Change PassTime(int now)
    {
        if (Stage == Stage.Offered && now >= Current!.OfferedAt + OfferLasts)
        {
            End(now);
            return Change.Expired;
        }
        if (Stage == Stage.Open && now >= Current!.Deadline && now > Current.BonusUntil)
        {
            WalkAway(now);
            return Change.Missed;
        }
        if (NextOfferAt == 0) PlanNext(now, 1);
        return Change.None;
    }

    /// <summary>While orders are paused, a deadline that comes up moves to the next midnight.</summary>
    public void HoldDeadline(int now)
    {
        if (Stage == Stage.Open && now >= Current!.Deadline) Current = Current with { Deadline = (now / Day + 1) * Day };
    }

    public HandoverResult HandOver(HandoverRequest request, int now, Func<string, IReadOnlyCollection<string>?> effectsOf)
    {
        if (_answered.TryGetValue(request.RequestId, out var earlier)) return earlier;
        var order = Current;
        HandoverResult result;
        if (order == null || Stage != Stage.Open || order.Id != request.OrderId || !order.Has(request.Contact) || request.Units != order.Amount
            || order.MovesTo != null || !MeetingNow(order, now) || request.Products.Length == 0
            || !request.Products.All(p => Suits(order.Wanted, order.Banned, effectsOf(p))))
        {
            result = new HandoverResult(request.RequestId, request.Seller, Outcome.Refused, 0, 0);
        }
        else
        {
            var outcome = order.Drops().First(d => d.Contact == request.Contact).Kind switch { Kind.Sting => Outcome.Busted, Kind.Setup => Outcome.Robbed, _ => Outcome.Paid };
            bool paid = outcome == Outcome.Paid;
            // Half of the whole job's price, so as much as one client pays.
            int bonus = now <= order.BonusUntil ? order.Pay : 0;
            result = new HandoverResult(request.RequestId, request.Seller, outcome, order.Amount, paid ? order.Pay + bonus : 0);
            if (order.Partner != null) Current = order.Without(request.Contact) with { HalfPaid = paid, BonusUntil = paid ? now + BonusLasts : 0, Trapped = !paid };
            else
            {
                if ((paid || order.HalfPaid) && !order.AnyTime) Progress = Progress.Finish();
                End(now);
            }
        }
        _answered[request.RequestId] = result;
        return result;
    }

    /// <summary>Every wanted effect and no banned one.</summary>
    public static bool Suits(string[] wanted, string[] banned, IReadOnlyCollection<string>? effects) =>
        effects != null && wanted.All(effects.Contains) && !banned.Any(effects.Contains);

    public static bool MeetingNow(Order order, int now) =>
        now <= order.BonusUntil || now < order.Deadline && (order.AnyTime || now % Day >= MeetingStarts);

    /// <summary>Changes the meetup to the place it was always going to move to. False if it isn't moving.</summary>
    public bool MoveSpot()
    {
        if (Stage != Stage.Open || Current?.MovesTo is not { } spot) return false;
        Current = Current with { Spot = spot, MovesTo = null };
        return true;
    }

    /// <summary>The robber went down, so the seller gets the product back. Null if there's nothing to give back.</summary>
    public HandoverResult? GiveBack(string requestId) => EndRobbery(requestId, Outcome.Returned);

    /// <summary>The robber got away with it. Null if there was no robbery, or it's already over.</summary>
    public HandoverResult? Keep(string requestId) => EndRobbery(requestId, Outcome.Kept);

    private HandoverResult? EndRobbery(string requestId, Outcome ending)
    {
        if (!_answered.TryGetValue(requestId, out var result) || result.Outcome != Outcome.Robbed) return null;
        return _answered[requestId] = result with { Outcome = ending };
    }

    /// <summary>The client leaves because their robber was knocked out before the handover. Costs nothing, and a job goes on with the other client.</summary>
    public bool GiveUp(int now)
    {
        if (Stage != Stage.Open) return false;
        if (Current is { Partner: not null } job && job.Trap() is { } trap) Current = job.Without(trap.Contact) with { Trapped = true };
        else
        {
            if (Current!.HalfPaid && !Current.AnyTime) Progress = Progress.Finish();
            End(now);
        }
        return true;
    }

    /// <summary>A tail saw where the crew lives, so the police watch the next three orders.</summary>
    public void LedHome() => History = History with { Watched = 3 };

    /// <summary>For when there's nothing to find at the meetup, so it can't be a trap.</summary>
    public void TurnReal()
    {
        if (Current == null) return;
        Current = Current with { Kind = Kind.Real, Partner = Current.Partner == null ? null : Current.Partner with { Kind = Kind.Real } };
        if (!Current.AnyTime) History = History with { LastBad = false };
    }

    // Not turning up only costs something if everyone was real and nobody's been served.
    private void WalkAway(int now)
    {
        if (Current!.Trap() == null && !Current.Trapped && !Current.HalfPaid && !Current.AnyTime) Progress = Progress.Miss();
        End(now);
    }

    public void Clear() => Restore(null, Stage.None, Progress.Start, 0);

    public void Restore(Order? order, Stage stage, Progress progress, int nextOfferAt, History history = default)
    {
        Current = order;
        Stage = stage;
        Progress = progress;
        NextOfferAt = nextOfferAt;
        History = history;
        _answered.Clear();
    }

    private bool IsOffered(string orderId) => Stage == Stage.Offered && Current?.Id == orderId;

    private void End(int now)
    {
        Stage = Stage.Done;
        if (Current is not { AnyTime: true }) PlanNext(now, _rng.Next(3, 6)); // test orders leave the real ones alone
    }

    /// <summary>After something else than an order, such as a party.</summary>
    public void Rest(int now) => PlanNext(now, _rng.Next(3, 6));

    // Between 9am and 6pm.
    private void PlanNext(int now, int days) => NextOfferAt = (now / Day + days) * Day + _rng.Next(9 * 60, 18 * 60 + 1);

    private string? _toldTooLate;

    /// <summary>
    /// A reply from either player's phone. The same tap can arrive twice, and both players can tap at once, so only the first answer counts.
    /// </summary>
    public Answered Reply(string orderId, Word word, int now)
    {
        if (word >= Word.Bait) return Answered.Ignored; // about the rat or a party, not the order
        if (Current?.Id == orderId)
        {
            if (word == Word.CallOff)
            {
                if (Stage != Stage.Open) return Answered.Ignored;
                WalkAway(now);
                return Answered.CalledOff;
            }
            if (word == Word.Ask && Stage == Stage.Offered && now < Current.OfferedAt + OfferLasts)
            {
                if (Current.Asked) return Answered.Ignored;
                Current = Current with { Asked = true };
                return Answered.Asked;
            }
            if (word == Word.More && Stage == Stage.Offered && now < Current.OfferedAt + OfferLasts)
            {
                if (Current.Haggled) return Answered.Ignored;
                var answer = Clients.Haggle(_rng, Current.Trap()?.Kind ?? Kind.Real);
                Current = Current with { Haggled = true, Pay = answer == Answered.Raised ? (int)Math.Round(Current.Pay * 0.12) * 10 : Current.Pay };
                if (answer == Answered.Walked) End(now);
                return answer;
            }
            if (word == Word.Accept && Accept(orderId, now)) return Answered.Accepted;
            if (word == Word.Pass && Pass(orderId, now)) return Answered.Passed;
            if (Current.Deadline > 0) return Answered.Ignored; // already taken
        }
        if (word is Word.Pass or Word.CallOff or Word.More || (orderId != "" && _toldTooLate == orderId)) return Answered.Ignored;
        _toldTooLate = orderId;
        return Answered.TooLate;
    }
}
