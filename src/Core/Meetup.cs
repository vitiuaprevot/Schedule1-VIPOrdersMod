using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>Who to send home, if anyone, and whether to put the due client at their spot.</summary>
public readonly record struct Move(string? SendHome, bool Bring);

/// <summary>Decides where the client should be. Remembers who was last put where.</summary>
public sealed class Meetup
{
    private const float Strayed = 8f;
    private string? _contact, _spot;

    /// <param name="contact">Who should be waiting now, or null.</param>
    /// <param name="playerNear">Someone would see the last client disappear.</param>
    /// <param name="metresAway">How far the due client is from their spot.</param>
    public Move Next(string? contact, string? spot, bool playerNear, float metresAway)
    {
        if (contact == null && (_contact == null || playerNear)) return default;
        var home = _contact != contact ? _contact : null;
        bool bring = contact != null && (_contact != contact || _spot != spot || metresAway > Strayed);
        (_contact, _spot) = (contact, spot);
        return new Move(home, bring);
    }

    /// <summary>Whether they still stand where someone else should be now. Then they go home even if a player sees it.</summary>
    public bool InTheWay(string me, IReadOnlyList<Drop> due) => _spot != null && due.Any(d => d.Contact != me && d.Spot == _spot) && due.All(d => d.Contact != me);

    public void Clear() => (_contact, _spot) = (null, null);
}
