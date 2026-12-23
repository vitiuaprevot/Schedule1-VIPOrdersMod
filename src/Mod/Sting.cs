using System.Collections;
using Il2CppScheduleOne.Law;
using Il2CppScheduleOne.Map;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Police;
using MelonLoader;
using UnityEngine;

namespace VipOrders;

/// <summary>What happens when the client turns out to be a cop.</summary>
internal static class Sting
{
    /// <summary>Runs on the game of whoever handed the product over.</summary>
    public static void MakeWanted(Player me)
    {
        me.CrimeData.SetPursuitLevel(PlayerCrimeData.EPursuitLevel.Arresting);
        me.CrimeData.AddCrime(new AttemptingToSell(), 1);
        me.CrimeData.RecordLastKnownPosition(true);
    }

    /// <summary>Runs on the host: a real officer takes the client's place and goes after the seller.</summary>
    public static IEnumerator Spring(Player seller, VipClient client)
    {
        // Give the client's line a moment, and the seller's game time to say they're wanted.
        yield return new WaitForSeconds(1.2f);
        for (float waited = 0; waited < 3f && Level(seller) == PlayerCrimeData.EPursuitLevel.None; waited += 0.25f)
            yield return new WaitForSeconds(0.25f);
        if (seller == null) yield break;

        var spot = client.Position;
        var station = PoliceStation.GetClosestPoliceStation(spot);
        var officer = station == null ? null : station.PullOfficer();
        MelonLogger.Msg($"Sting: wanted level {Level(seller)}, officers left at the station {station?.OfficerPool?.Count ?? -1}, got one: {officer != null}.");
        if (officer == null)
        {
            officer = PoliceOfficer.GetNearestOfficer(spot, out _, true);
            if (officer == null) { MelonLogger.Warning("Sting: no officer is free."); yield break; }
        }

        client.Movement.Warp(VipClient.Home);
        officer.Activate();
        officer.Movement.Warp(spot);
        yield return new WaitForSeconds(0.2f);
        if (officer == null || seller == null) yield break;
        // Leaving the station can put the officer back at its door, so place them again if needed.
        if (Vector3.Distance(officer.transform.position, spot) > 5f) officer.Movement.Warp(spot);
        officer.BeginFootPursuit_Networked(seller.PlayerCode, false);
        if (station != null) station.Dispatch(2, seller, PoliceStation.EDispatchType.Auto, true);

        for (int check = 1; check <= 2; check++)
        {
            yield return new WaitForSeconds(2f);
            if (officer == null || seller == null) yield break;
            bool chasing = officer.PursuitBehaviour.Active;
            MelonLogger.Msg($"Sting check {check}: chasing {chasing}, {Vector3.Distance(officer.transform.position, seller.transform.position):F1} m away, visible {officer.isVisible}, wanted level {Level(seller)}.");
            if (chasing || Level(seller) == PlayerCrimeData.EPursuitLevel.None) yield break;
            officer.BeginFootPursuit_Networked(seller.PlayerCode, false);
        }
    }

    private static PlayerCrimeData.EPursuitLevel Level(Player? player) =>
        player == null ? PlayerCrimeData.EPursuitLevel.None : player.CrimeData.CurrentPursuitLevel;
}
