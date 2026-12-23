using System.Collections.Generic;

namespace VipOrders.Core;

public enum Stage { None, Offered, Open, Done }
public enum Outcome { Refused, Paid, Busted }

public sealed record Order(string Id, int Amount, int Pay, bool IsCop);
public sealed record HandoverRequest(string RequestId, string OrderId, string Seller, int Units);
public sealed record HandoverResult(string RequestId, string Seller, Outcome Outcome, int Units, int Pay);

/// <summary>The host's record of the current order. Only the host changes it.</summary>
public sealed class OrderBook
{
    private readonly Dictionary<string, HandoverResult> _answered = new();

    public Order? Current { get; private set; }
    public Stage Stage { get; private set; } = Stage.None;

    public bool Offer(Order order)
    {
        if (Stage is Stage.Offered or Stage.Open) return false;
        Current = order;
        Stage = Stage.Offered;
        return true;
    }

    public bool Accept(string orderId) => Move(orderId, Stage.Open);
    public bool Pass(string orderId) => Move(orderId, Stage.Done);

    public HandoverResult HandOver(HandoverRequest request)
    {
        if (_answered.TryGetValue(request.RequestId, out var earlier)) return earlier;
        var order = Current;
        HandoverResult result;
        if (order == null || Stage != Stage.Open || order.Id != request.OrderId || request.Units != order.Amount)
        {
            result = new HandoverResult(request.RequestId, request.Seller, Outcome.Refused, 0, 0);
        }
        else
        {
            Stage = Stage.Done;
            result = order.IsCop
                ? new HandoverResult(request.RequestId, request.Seller, Outcome.Busted, order.Amount, 0)
                : new HandoverResult(request.RequestId, request.Seller, Outcome.Paid, order.Amount, order.Pay);
        }
        _answered[request.RequestId] = result;
        return result;
    }

    public void Clear()
    {
        Current = null;
        Stage = Stage.None;
        _answered.Clear();
    }

    private bool Move(string orderId, Stage next)
    {
        if (Stage != Stage.Offered || Current?.Id != orderId) return false;
        Stage = next;
        return true;
    }
}
