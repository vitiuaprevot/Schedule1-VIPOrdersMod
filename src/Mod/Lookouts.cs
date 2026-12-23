using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.Law;
using Il2CppScheduleOne.Map;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Police;
using MelonLoader;
using UnityEngine;
using UnityEngine.AI;
using VipOrders.Core;

namespace VipOrders;

/// <summary>The officers hiding near a sting. Only the host controls them; the game shows them to both players.</summary>
internal static class Lookouts
{
    private sealed record Hider(PoliceOfficer Officer, Vector3 Spot, float SearchChance);

    private static readonly List<Hider> Hidden = new();

    /// <summary>Puts one or two officers near the client and says how many. None if there's no officer or nowhere to stand.</summary>
    public static int Hide(VipContact client, Vector3 stand, System.Random rng)
    {
        Release();
        var station = PoliceStation.GetClosestPoliceStation(stand);
        if (station == null) return 0;
        foreach (var place in FindPlaces(client, stand, rng.Next(1, 3), rng))
        {
            var officer = station.PullOfficer();
            if (officer == null) break;
            var spot = new Vector3(place.X, place.Y, place.Z);
            Hidden.Add(new Hider(officer, spot, officer.BodySearchChance));
            officer.Activate();
            // Keep them there while nobody's looking, and stop them searching the crew before the handover.
            officer.AutoDeactivate = false;
            officer.BodySearchChance = 0f;
            officer.Movement.Warp(spot);
            MelonLogger.Msg($"Sting: an officer is waiting at {spot:F1}, {place.FromClient:F0} m from the client ({place.Cover}).");
        }
        return Hidden.Count;
    }

    /// <summary>Call often. Officers stand still and watch the client, unless they have a reason to run.</summary>
    public static void Hold(Vector3 stand)
    {
        foreach (var hider in Hidden)
        {
            var officer = hider.Officer;
            if (officer == null || !officer.IsConscious || officer.PursuitBehaviour.Active) continue;
            float strayed = Vector3.Distance(officer.transform.position, hider.Spot);
            if (strayed > 6f) officer.Movement.Warp(hider.Spot); // leaving the station can put them back at its door
            else if (strayed > 1.5f) officer.Movement.SetDestination(hider.Spot);
            else officer.Movement.FacePoint(stand, 0.5f);
        }
    }

    /// <summary>The meetup's over. The game takes them back to the station once nobody can see them.</summary>
    public static void Release()
    {
        foreach (var hider in Hidden)
        {
            if (hider.Officer == null) continue;
            hider.Officer.AutoDeactivate = true;
            hider.Officer.BodySearchChance = hider.SearchChance;
        }
        Hidden.Clear();
    }

    /// <summary>For leaving a game, when the officers are already gone.</summary>
    public static void Forget() => Hidden.Clear();

    /// <summary>Runs on the game of whoever handed the product over.</summary>
    public static void MakeWanted(Player me)
    {
        me.CrimeData.SetPursuitLevel(PlayerCrimeData.EPursuitLevel.Arresting);
        me.CrimeData.AddCrime(new AttemptingToSell(), 1);
        me.CrimeData.RecordLastKnownPosition(true);
    }

    /// <summary>Runs on the host: the hidden officers go after the seller, from where they were.</summary>
    public static IEnumerator Spring(Player seller, Vector3 stand)
    {
        var officers = Hidden.Select(h => h.Officer).ToList();
        // Give the client's line a moment, and the seller's game time to say they're wanted.
        yield return new WaitForSeconds(1.2f);
        for (float waited = 0; waited < 3f && Level(seller) == PlayerCrimeData.EPursuitLevel.None; waited += 0.25f)
            yield return new WaitForSeconds(0.25f);
        if (seller == null) yield break;

        bool Able(PoliceOfficer o) => o != null && o.IsConscious;
        foreach (var officer in officers.Where(Able)) officer.BeginFootPursuit_Networked(seller.PlayerCode, false);
        MelonLogger.Msg($"Sting: wanted level {Level(seller)}, {officers.Count(Able)} of {officers.Count} officers running in.");
        // Knocking them out first doesn't save anyone: the client calls the station.
        if (!officers.Any(Able))
        {
            var station = PoliceStation.GetClosestPoliceStation(stand);
            if (station != null) station.Dispatch(2, seller, PoliceStation.EDispatchType.Auto, true);
        }

        for (int check = 1; check <= 2; check++)
        {
            yield return new WaitForSeconds(2f);
            if (seller == null || Level(seller) == PlayerCrimeData.EPursuitLevel.None) yield break;
            foreach (var officer in officers.Where(Able))
            {
                bool chasing = officer.PursuitBehaviour.Active;
                MelonLogger.Msg($"Sting check {check}: chasing {chasing}, {Vector3.Distance(officer.transform.position, seller.transform.position):F1} m away, wanted level {Level(seller)}.");
                if (!chasing) officer.BeginFootPursuit_Networked(seller.PlayerCode, false);
            }
        }
    }

    /// <summary>Walkable, outdoors, with room to stand, and somewhere the client could walk to.</summary>
    private static List<Place> FindPlaces(VipContact client, Vector3 stand, int count, System.Random rng)
    {
        var walker = client.gameObject.GetComponent<Il2CppScheduleOne.NPCs.NPC>();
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
                if (walker == null || !walker.Movement.CanGetTo(spot, 1.5f)) continue;
                var cover = !Physics.Linecast(eye, head) ? Cover.Open : SeenNearby(eye, head) ? Cover.Corner : Cover.Behind;
                float fromPlayer = players.Count == 0 ? 999f : players.Min(p => Vector3.Distance(p, spot));
                places.Add(new Place(spot.x, spot.y, spot.z, Vector3.Distance(spot, stand), fromPlayer, cover));
            }
        var chosen = HidingPlaces.Choose(places.OrderBy(_ => rng.Next()), count);
        MelonLogger.Msg($"Sting: {places.Count} places to hide, {places.Count(p => p.Cover == Cover.Corner)} of them corners. Using {chosen.Count}.");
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

    private static PlayerCrimeData.EPursuitLevel Level(Player? player) =>
        player == null ? PlayerCrimeData.EPursuitLevel.None : player.CrimeData.CurrentPursuitLevel;
}
