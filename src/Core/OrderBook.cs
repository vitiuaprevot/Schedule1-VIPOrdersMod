using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

public enum Stage { None, Offered, Open, Done }
public enum Outcome { Refused, Paid, Busted, Robbed, Returned, Kept }
public enum Change { None, Expired, Missed }

/// <summary>Times are total in-game minutes. Deadline is 0 until accepted. AnyTime is for test orders. Odd: the text sounds off. MovesTo: the client will change the place to this.</summary>
public sealed record Order(string Id, string Contact, string[] Wanted, string[] Banned, int Amount, int Pay, int Days,
    string Spot, Kind Kind, int OfferedAt, int Deadline, bool AnyTime, bool Odd = false, string? MovesTo = null, bool Asked = false);
public sealed record HandoverRequest(string RequestId, string OrderId, string Seller, int Units, string[] Products);
public sealed record HandoverResult(string RequestId, string Seller, Outcome Outcome, int Units, int Pay);

/// <summary>What a player can answer by text.</summary>
public enum Word { Pass, Accept, Ask, CallOff }

/// <summary>What a tapped reply did.</summary>
public enum Answered { Ignored, Accepted, Passed, TooLate, Asked, CalledOff }

/// <summary>The host's record of the current order and the crew's level. Only the host changes it.</summary>
public sealed class OrderBook
{
    public const int Day = 1440, OfferLasts = 720, MeetingStarts = 16 * 60;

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
        if (!order.AnyTime) History = new History(History.Orders + 1, order.Kind != Kind.Real, System.Math.Max(0, History.Watched - 1));
        return true;
    }

    public bool Accept(string orderId, int now)
    {
        if (!IsOffered(orderId) || now >= Current!.OfferedAt + OfferLasts) return false;
        Current = Current with { Deadline = (now / Day + Current.Days + 1) * Day };
        Stage = Stage.Open;
        return true;
    }

    public bool Pass(string orderId, int now)
    {
        if (!IsOffered(orderId)) return false;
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
        if (Stage == Stage.Open && now >= Current!.Deadline)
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
        if (order == null || Stage != Stage.Open || order.Id != request.OrderId || request.Units != order.Amount
            || order.MovesTo != null || !MeetingNow(order, now) || request.Products.Length == 0
            || !request.Products.All(p => Suits(order.Wanted, order.Banned, effectsOf(p))))
        {
            result = new HandoverResult(request.RequestId, request.Seller, Outcome.Refused, 0, 0);
        }
        else
        {
            if (order.Kind == Kind.Real && !order.AnyTime) Progress = Progress.Finish();
            End(now);
            var outcome = order.Kind switch { Kind.Sting => Outcome.Busted, Kind.Setup => Outcome.Robbed, _ => Outcome.Paid };
            result = new HandoverResult(request.RequestId, request.Seller, outcome, order.Amount, outcome == Outcome.Paid ? order.Pay : 0);
        }
        _answered[request.RequestId] = result;
        return result;
    }

    /// <summary>Every wanted effect and no banned one.</summary>
    public static bool Suits(string[] wanted, string[] banned, IReadOnlyCollection<string>? effects) =>
        effects != null && wanted.All(effects.Contains) && !banned.Any(effects.Contains);

    public static bool MeetingNow(Order order, int now) =>
        now < order.Deadline && (order.AnyTime || now % Day >= MeetingStarts);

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

    /// <summary>The client leaves because their robber was knocked out before the handover. Costs nothing.</summary>
    public bool GiveUp(int now)
    {
        if (Stage != Stage.Open) return false;
        End(now);
        return true;
    }

    /// <summary>A tail saw where the crew lives, so the police watch the next three orders.</summary>
    public void LedHome() => History = History with { Watched = 3 };

    /// <summary>For when there's nothing to find at the meetup, so it can't be a trap.</summary>
    public void TurnReal()
    {
        if (Current == null) return;
        Current = Current with { Kind = Kind.Real };
        if (!Current.AnyTime) History = History with { LastBad = false };
    }

    // Not turning up only costs something if the client was real.
    private void WalkAway(int now)
    {
        if (Current!.Kind == Kind.Real && !Current.AnyTime) Progress = Progress.Miss();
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

    // Between 9am and 6pm.
    private void PlanNext(int now, int days) => NextOfferAt = (now / Day + days) * Day + _rng.Next(9 * 60, 18 * 60 + 1);

    private string? _toldTooLate;

    /// <summary>
    /// A reply from either player's phone. The same tap can arrive twice, and both players can tap at once, so only the first answer counts.
    /// </summary>
    public Answered Reply(string orderId, Word word, int now)
    {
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
            if (word == Word.Accept && Accept(orderId, now)) return Answered.Accepted;
            if (word == Word.Pass && Pass(orderId, now)) return Answered.Passed;
            if (Current.Deadline > 0) return Answered.Ignored; // already taken
        }
        if (word is Word.Pass or Word.CallOff || (orderId != "" && _toldTooLate == orderId)) return Answered.Ignored;
        _toldTooLate = orderId;
        return Answered.TooLate;
    }
}
