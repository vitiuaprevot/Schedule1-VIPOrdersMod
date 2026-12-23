using System;

namespace VipOrders.Core;

public enum Nudge { None, Carrying, LastDay }

/// <summary>Reminders about the current order. Each player's game works out its own.</summary>
public sealed class Nudges
{
    private string? _id;
    private bool _carrying, _lastDay;

    public Nudge Next(SharedOrder? order, int now, Func<bool> carrying)
    {
        if (order is not { Stage: Stage.Open }) return Nudge.None;
        if (_id != order.Id) (_id, _carrying, _lastDay) = (order.Id, false, false);
        if (!_lastDay && now >= order.Deadline - OrderBook.Day + OrderBook.MeetingStarts)
        {
            _lastDay = true;
            return Nudge.LastDay;
        }
        bool had = _carrying;
        _carrying = carrying();
        return _carrying && !had ? Nudge.Carrying : Nudge.None;
    }
}
