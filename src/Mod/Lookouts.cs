using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.Law;
using Il2CppScheduleOne.Map;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Police;
using MelonLoader;
using UnityEngine;
using VipOrders.Core;

namespace VipOrders;

/// <summary>The officers hiding near a sting. Only the host controls them; the game shows them to both players.</summary>
internal static class Lookouts
{
    private sealed record Hider(PoliceOfficer Officer, Vector3 Spot, float SearchChance);

    private static readonly List<Hider> Hidden = new();

    private static float _placedAt;

    /// <summary>For the test key: one of the hidden officers.</summary>
    public static Transform? Body => Hidden.Count > 0 && Hidden[0].Officer != null ? Hidden[0].Officer.transform : null;

    /// <summary>One who hasn't been knocked out.</summary>
    public static Transform? Awake => Hidden.FirstOrDefault(h => h.Officer != null && h.Officer.IsConscious)?.Officer.transform;

    public static bool IsHiding(Vector3 point) => Hidden.Any(h => h.Officer != null && Vector3.Distance(h.Officer.transform.position, point) < 6f);

    /// <summary>Puts one or two officers near the client and says how many. None if there's no officer or nowhere to stand.</summary>
    public static int Hide(VipContact client, Vector3 stand, System.Random rng, int? count = null)
    {
        Release();
        _placedAt = Time.time;
        foreach (var place in Hideouts.Find(client, stand, count ?? rng.Next(1, 3), rng))
        {
            var officer = FromStation(stand) ?? FromTheStreets();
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

    private static PoliceOfficer? FromStation(Vector3 stand)
    {
        var stations = PoliceStation.PoliceStations.ToArray().Where(s => s != null).OrderBy(s => Vector3.Distance(s.transform.position, stand)).ToList();
        Hideouts.Log($"Officers free at each station, nearest first: {string.Join(", ", stations.Select(s => s.OfficerPool.Count))}.");
        foreach (var station in stations)
            if (station.OfficerPool.Count > 0 && station.PullOfficer() is { } officer) return officer;
        return null;
    }

    /// <summary>In the evening everyone can be out on patrol. Then one who's out of sight leaves their patrol for this.</summary>
    private static PoliceOfficer? FromTheStreets()
    {
        var all = PoliceOfficer.Officers.ToArray();
        var players = Player.PlayerList.ToArray().Where(p => p != null).Select(p => p.transform.position).ToList();
        var cops = all.Select((o, i) => (o, i)).Where(x => x.o != null && Hidden.All(h => h.Officer != x.o)).Select(x => new Cop(x.i, DutyOf(x.o), x.o.IsConscious,
            players.Count == 0 ? 999f : players.Min(p => Vector3.Distance(p, x.o.transform.position)))).ToList();
        Hideouts.Log($"The station's empty. {cops.Count} officers are out: {string.Join(", ", cops.Select(c => $"{c.Duty} {c.FromPlayer:F0} m"))}.");
        if (Borrowing.Choose(cops, 1) is not [var id]) return null;
        Relieve(all[id]);
        return all[id];
    }

    private static Duty DutyOf(PoliceOfficer o)
    {
        if (o.PursuitBehaviour.Active || o.VehiclePursuitBehaviour.Active || o.BodySearchBehaviour.Active || o.VehiclePatrolBehaviour.Enabled
            || o.AssignedVehicle != null || o.IsInVehicle || o.CheckpointBehaviour.IsSearching) return Duty.Busy;
        if (o.CheckpointBehaviour.Enabled) return Duty.Checkpoint;
        if (o.SentryBehaviour.Enabled) return Duty.Guard;
        return o.FootPatrolBehaviour.Enabled ? Duty.Patrol : Duty.None;
    }

    /// <summary>Takes an officer off what they were doing, so the rest of their patrol doesn't wait for them.</summary>
    private static void Relieve(PoliceOfficer officer)
    {
        switch (DutyOf(officer))
        {
            case Duty.Patrol:
                officer.FootPatrolBehaviour.Group?.Members.Remove(officer);
                officer.FootPatrolBehaviour.Disable_Networked(null);
                break;
            case Duty.Guard: officer.UnassignFromSentryLocation(); break;
            case Duty.Checkpoint: officer.UnassignFromCheckpoint(); break;
        }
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

    /// <summary>Call often. They come over, instead of staying where they are.</summary>
    public static void WalkTo(Vector3 stand)
    {
        foreach (var hider in Hidden)
            if (hider.Officer is { IsConscious: true } officer && !officer.Movement.IsMoving) officer.Movement.SetDestination(stand);
    }

    /// <summary>They turn around, and the game takes them back.</summary>
    public static void WalkOff()
    {
        foreach (var hider in Hidden)
            if (hider.Officer is { IsConscious: true } officer) officer.Movement.SetDestination(hider.Spot);
        Release();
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
