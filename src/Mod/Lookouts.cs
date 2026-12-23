using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.Law;
using Il2CppScheduleOne.Map;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Police;
using MelonLoader;
using UnityEngine;

namespace VipOrders;

/// <summary>The officers hiding near a sting. Only the host controls them; the game shows them to both players.</summary>
internal static class Lookouts
{
    private sealed record Hider(PoliceOfficer Officer, Vector3 Spot, float SearchChance);

    private static readonly List<Hider> Hidden = new();

    private static float _placedAt;

    /// <summary>Puts one or two officers near the client and says how many. None if there's no officer or nowhere to stand.</summary>
    public static int Hide(VipContact client, Vector3 stand, System.Random rng)
    {
        Release();
        var station = PoliceStation.GetClosestPoliceStation(stand);
        if (station == null) return 0;
        _placedAt = Time.time;
        foreach (var place in Hideouts.Find(client, stand, rng.Next(1, 3), rng))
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
            Hideouts.Log($"An officer is waiting at {spot:F1}, {place.FromClient:F0} m from the client ({place.Cover}).");
        }
        return Hidden.Count;
    }

    /// <summary>Call often. Officers stand still and watch the client, unless they have a reason to run.</summary>
    public static void Hold(Vector3 stand)
    {
        foreach (var hider in Hidden)
        {
            var officer = hider.Officer;
            if (officer != null) Hideouts.KeepAt(officer, hider.Spot, stand, Time.time - _placedAt < 5f);
        }
    }

    /// <summary>The meetup's over. The game takes them back to the station once nobody can see them.</summary>
    public static void Release()
    {
        LetGo(Hidden);
        Hidden.Clear();
    }

    private static void LetGo(List<Hider> hiders)
    {
        foreach (var hider in hiders)
        {
            if (hider.Officer == null) continue;
            hider.Officer.AutoDeactivate = true;
            hider.Officer.BodySearchChance = hider.SearchChance;
        }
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
    public static void Spring(Player seller, Vector3 stand)
    {
        // Taken off the list, so the end of the meetup doesn't let them go before they've started running.
        var hiders = Hidden.ToList();
        Hidden.Clear();
        MelonCoroutines.Start(Chase(seller, stand, hiders));
    }

    private static IEnumerator Chase(Player seller, Vector3 stand, List<Hider> hiders)
    {
        try
        {
            var chase = ChaseSeller(seller, stand, hiders.Select(h => h.Officer).ToList());
            while (chase.MoveNext()) yield return chase.Current;
        }
        finally { LetGo(hiders); }
    }

    private static IEnumerator ChaseSeller(Player seller, Vector3 stand, List<PoliceOfficer> officers)
    {
        // Give the client's line a moment, and the seller's game time to say they're wanted.
        yield return new WaitForSeconds(1.2f);
        for (float waited = 0; waited < 3f && Level(seller) == PlayerCrimeData.EPursuitLevel.None; waited += 0.25f)
            yield return new WaitForSeconds(0.25f);
        if (seller == null) yield break;

        bool Able(PoliceOfficer o) => o != null && o.IsConscious;
        foreach (var officer in officers.Where(Able)) officer.BeginFootPursuit_Networked(seller.PlayerCode, false);
        MelonLogger.Msg($"Sting: wanted level {Level(seller)}, {officers.Count(Able)} of {officers.Count} officers running in.");
        // Knocking them out first doesn't save anyone: the client calls the station.
        bool called = false;
        void CallStation()
        {
            if (called) return;
            called = true;
            var station = PoliceStation.GetClosestPoliceStation(stand);
            if (station != null) station.Dispatch(2, seller, PoliceStation.EDispatchType.Auto, true);
        }
        if (!officers.Any(Able)) CallStation();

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
            if (check == 2 && !officers.Any(o => Able(o) && o.PursuitBehaviour.Active)) CallStation();
        }
    }

    private static PlayerCrimeData.EPursuitLevel Level(Player? player) =>
        player == null ? PlayerCrimeData.EPursuitLevel.None : player.CrimeData.CurrentPursuitLevel;
}
