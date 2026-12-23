using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using VipOrders.Core;

namespace VipOrders;

/// <summary>The free ground around a deal spot. It comes out the same on both players' games.</summary>
internal sealed record PartyFloor(Vector3 Middle, IReadOnlyList<Vector3> Free, Vector3 Speaker, Floor Plan)
{
    private const float Step = 1.3f, Reach = 5.3f;

    /// <summary>Null if there isn't enough room for a party.</summary>
    public static PartyFloor? At(string spot)
    {
        if (GameFacts.Spot(spot)?.CustomerStandPoint is not { } stand) return null;
        PartyFloor? best = null;
        foreach (var forward in new[] { 1.9f, 3f, 4.5f })
        {
            var middle = stand.position + stand.forward * forward;
            var free = new Dictionary<(float X, float Z), Vector3>();
            for (int x = -4; x <= 4; x++)
                for (int z = -4; z <= 4; z++)
                {
                    var want = middle + new Vector3(x * Step, 0, z * Step);
                    if (Vector3.Distance(want, middle) <= Reach && NavMesh.SamplePosition(want, out var hit, 0.35f, NavMesh.AllAreas) && Math.Abs(hit.position.y - middle.y) < 0.8f
                        && Hideouts.HasRoom(hit.position) && Hideouts.Open(middle + Vector3.up * 1.2f, hit.position + Vector3.up * 1.2f)) free[(x * Step, z * Step)] = hit.position;
                }
            if (free.Count <= (best?.Free.Count ?? 0) || Floor.Plan(free.Keys, new System.Random(1), Party.MostGuests, Voices.Crowd.Count) is not { } plan) continue;
            best = new PartyFloor(middle, free.Values.ToList(), free[(plan.Speaker.X, plan.Speaker.Z)], plan) { Places = plan.Guests.Concat(plan.Crowd).Select(t => free[(t.X, t.Z)]).ToList() };
        }
        return best;
    }

    /// <summary>First the ones for the guests, then the ones for the crowd.</summary>
    public IReadOnlyList<Vector3> Places { get; private init; } = Array.Empty<Vector3>();
}
