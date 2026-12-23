using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

public enum Stage { None, Offered, Open, Done }
public enum Outcome { Refused, Paid, Busted }
public enum Change { None, Expired, Missed }

/// <summary>Times are total in-game minutes. Deadline is 0 until accepted. AnyTime is for test orders.</summary>
public sealed record Order(string Id, string Contact, string[] Wanted, string[] Banned, int Amount, int Pay, int Days,
    string Spot, bool IsCop, int OfferedAt, int Deadline, bool AnyTime);
public sealed record HandoverRequest(string RequestId, string OrderId, string Seller, int Units, string[] Products);
public sealed record HandoverResult(string RequestId, string Seller, Outcome Outcome, int Units, int Pay);

/// <summary>What a tapped reply did.</summary>
public enum Answered { Ignored, Accepted, Passed, TooLate }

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

    /// <summary>When the next order may come. 0 means it hasn't been planned yet.</summary>
    public int NextOfferAt { get; private set; }

    public bool Offer(Order order)
    {
        if (Stage is Stage.Offered or Stage.Open) return false;
        Current = order;
        Stage = Stage.Offered;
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
            Progress = Progress.Miss();
            End(now);
            return Change.Missed;
        }
        if (NextOfferAt == 0) PlanNext(now, 1);
        return Change.None;
    }

    public HandoverResult HandOver(HandoverRequest request, int now, Func<string, IReadOnlyCollection<string>?> effectsOf)
    {
        if (_answered.TryGetValue(request.RequestId, out var earlier)) return earlier;
        var order = Current;
        HandoverResult result;
        if (order == null || Stage != Stage.Open || order.Id != request.OrderId || request.Units != order.Amount
            || !MeetingNow(order, now) || request.Products.Length == 0
            || !request.Products.All(p => Suits(order.Wanted, order.Banned, effectsOf(p))))
        {
            result = new HandoverResult(request.RequestId, request.Seller, Outcome.Refused, 0, 0);
        }
        else
        {
            if (!order.IsCop) Progress = Progress.Finish();
            End(now);
            result = order.IsCop
                ? new HandoverResult(request.RequestId, request.Seller, Outcome.Busted, order.Amount, 0)
                : new HandoverResult(request.RequestId, request.Seller, Outcome.Paid, order.Amount, order.Pay);
        }
        _answered[request.RequestId] = result;
        return result;
    }

    /// <summary>Every wanted effect and no banned one.</summary>
    public static bool Suits(string[] wanted, string[] banned, IReadOnlyCollection<string>? effects) =>
        effects != null && wanted.All(effects.Contains) && !banned.Any(effects.Contains);

    public static bool MeetingNow(Order order, int now) =>
        now < order.Deadline && (order.AnyTime || now % Day >= MeetingStarts);

    public void Clear() => Restore(null, Stage.None, Progress.Start, 0);

    public void Restore(Order? order, Stage stage, Progress progress, int nextOfferAt)
    {
        Current = order;
        Stage = stage;
        Progress = progress;
        NextOfferAt = nextOfferAt;
        _answered.Clear();
    }

    private bool IsOffered(string orderId) => Stage == Stage.Offered && Current?.Id == orderId;

    private void End(int now)
    {
        Stage = Stage.Done;
        PlanNext(now, _rng.Next(3, 6));
    }

    // Between 9am and 6pm.
    private void PlanNext(int now, int days) => NextOfferAt = (now / Day + days) * Day + _rng.Next(9 * 60, 18 * 60 + 1);

    private string? _toldTooLate;

    /// <summary>
    /// A reply from either player's phone. The same tap can arrive twice, and both players can tap at once, so only the first answer counts.
    /// </summary>
    public Answered Reply(string orderId, bool yes, int now)
    {
        if (Current?.Id == orderId)
        {
            if (yes ? Accept(orderId, now) : Pass(orderId, now)) return yes ? Answered.Accepted : Answered.Passed;
            if (Current.Deadline > 0) return Answered.Ignored; // already taken
        }
        if (!yes || (orderId != "" && _toldTooLate == orderId)) return Answered.Ignored;
        _toldTooLate = orderId;
        return Answered.TooLate;
    }
}
