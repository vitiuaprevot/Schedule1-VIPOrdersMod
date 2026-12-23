using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>One player pointing someone out to the other. Says nothing about whether they're a threat, because the caller can't know.</summary>
public sealed record CallOut(string Id, string Caller, bool Cop, float X, float Y, float Z);

/// <summary>Someone a player might be pointing at. OffCentre is in degrees from the middle of the screen.</summary>
public readonly record struct Seen(int Id, float Metres, float OffCentre, bool Clear);

public static class Aim
{
    private const float Farthest = 70f, Slack = 1.5f, HalfBody = 0.5f;

    /// <summary>Whoever is closest to the crosshair and in plain view, or null.</summary>
    public static int? Pick(IEnumerable<Seen> people)
    {
        var hit = people.Where(p => p.Clear && p.Metres <= Farthest && p.OffCentre <= Slack + MathF.Atan2(HalfBody, p.Metres) * 180f / MathF.PI)
            .OrderBy(p => p.OffCentre).Take(1).ToList();
        return hit.Count == 0 ? null : hit[0].Id;
    }
}

/// <summary>The call-outs this player has seen.</summary>
public sealed class CallOutBoard
{
    private readonly HashSet<string> _known = new();

    /// <summary>False if this one has been shown before.</summary>
    public bool Add(CallOut call) => _known.Add(call.Id);
}
