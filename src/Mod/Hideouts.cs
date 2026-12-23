using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;
using UnityEngine.AI;
using VipOrders.Core;

namespace VipOrders;

/// <summary>Finds places around a spot where someone could wait or turn up without being noticed at once.</summary>
internal static class Hideouts
{
    public static List<Place> Find(VipContact client, Vector3 stand, int count, System.Random rng) =>
        client.gameObject.GetComponent<NPC>() is { } npc ? Find(npc, stand, count, rng) : new();

    /// <summary>Walkable, outdoors, with room to stand, and somewhere <paramref name="walker"/> could walk to.</summary>
    public static List<Place> Find(NPC walker, Vector3 stand, int count, System.Random rng)
    {
        var players = Player.PlayerList.ToArray().Where(p => p != null).Select(p => p.transform.position).ToList();
        var eye = stand + Vector3.up * 1.6f;
        var places = new List<Place>();
        foreach (float metres in new[] { 18f, 23f, 28f, 33f })
            for (int angle = 0; angle < 360; angle += 15)
            {
                var guess = stand + Quaternion.Euler(0, angle, 0) * Vector3.forward * metres;
                if (!NavMesh.SamplePosition(guess, out var hit, 3f, NavMesh.AllAreas)) continue;
                var spot = hit.position;
                if (Math.Abs(spot.y - stand.y) > 4f) continue;
                var head = spot + Vector3.up * 1.6f;
                if (Physics.Raycast(head, Vector3.up, 30f)) continue; // indoors
                if (Physics.CheckSphere(spot + Vector3.up, 0.35f)) continue; // inside something
                if (!walker.Movement.CanGetTo(spot, 1.5f)) continue;
                var cover = !Physics.Linecast(eye, head) ? Cover.Open : SeenNearby(eye, head) ? Cover.Corner : Cover.Behind;
                float fromPlayer = players.Count == 0 ? 999f : players.Min(p => Vector3.Distance(p, spot));
                places.Add(new Place(spot.x, spot.y, spot.z, Vector3.Distance(spot, stand), fromPlayer, cover));
            }
        var chosen = HidingPlaces.Choose(places.OrderBy(_ => rng.Next()), count);
        MelonLogger.Msg($"{places.Count} places to hide, {places.Count(p => p.Cover == Cover.Corner)} of them corners. Using {chosen.Count}.");
        return chosen;
    }

    private static bool SeenNearby(Vector3 eye, Vector3 head)
    {
        for (int angle = 0; angle < 360; angle += 45)
        {
            var step = head + Quaternion.Euler(0, angle, 0) * Vector3.forward * 3f;
            if (!Physics.Linecast(head, step) && !Physics.Linecast(eye, step)) return true;
        }
        return false;
    }
}
