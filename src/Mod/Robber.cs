using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.Cartel;
using Il2CppScheduleOne.Combat;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;

namespace VipOrders;

/// <summary>One of the game's own thugs, hiding near a setup. Only the host controls them.</summary>
internal static class Robber
{
    public enum Fight { None, Going, Beaten, GotAway }

    private const float GetsAwayAfter = 90f, GetsAwayAt = 60f;

    private static readonly List<CartelGoon> Leaving = new();
    private static CartelGoon? _goon;
    private static Vector3 _spot;
    private static Player? _seller;
    private static float _until, _chaseAgainAt;

    /// <summary>Puts a robber near the client. False if none is free or there's nowhere to stand.</summary>
    public static bool Hide(VipContact client, Vector3 stand, System.Random rng)
    {
        Leave();
        var pool = Cartel.Instance == null ? null : Cartel.Instance.GoonPool;
        if (pool == null || pool.UnspawnedGoonCount == 0) return false;
        var place = Hideouts.Find(client, stand, 1, rng).FirstOrDefault();
        if (place.FromClient == 0) return false;
        _spot = new Vector3(place.X, place.Y, place.Z);
        _goon = pool.SpawnGoon(_spot);
        return _goon != null;
    }

    /// <summary>Call often before the handover. False once they've been knocked out.</summary>
    public static bool Hold(Vector3 stand)
    {
        if (_goon == null || !_goon.IsConscious) return false;
        if (_goon.Behaviour.CombatBehaviour.Active) return true;
        float strayed = Vector3.Distance(_goon.transform.position, _spot);
        if (strayed > 6f) _goon.Movement.Warp(_spot);
        else if (strayed > 1.5f) _goon.Movement.SetDestination(_spot);
        else _goon.Movement.FacePoint(stand, 0.5f);
        return true;
    }

    public static void Attack(Player seller)
    {
        if (_goon == null) return;
        _seller = seller;
        _until = Time.time + GetsAwayAfter;
        Chase();
    }

    /// <summary>Call often after the handover. Says once how the fight ended.</summary>
    public static Fight Tick()
    {
        Clean();
        if (_until == 0) return Fight.None;
        if (_goon == null || !_goon.IsConscious)
        {
            var ending = _goon == null ? Fight.GotAway : Fight.Beaten;
            Leave();
            return ending;
        }
        if (_seller == null || _seller.IsArrested || _seller.IsUnconscious || !_seller.Health.IsAlive || Time.time > _until
            || Vector3.Distance(_goon.transform.position, _seller.transform.position) > GetsAwayAt)
        {
            Leave();
            return Fight.GotAway;
        }
        if (Time.time > _chaseAgainAt && !_goon.Behaviour.CombatBehaviour.Active) Chase();
        return Fight.Going;
    }

    public static bool Fighting => _until > 0;

    /// <summary>They go once nobody's close enough to see it.</summary>
    public static void Leave()
    {
        if (_goon != null)
        {
            if (_goon.Behaviour.CombatBehaviour.Active) _goon.Behaviour.CombatBehaviour.Disable_Networked(null);
            Leaving.Add(_goon);
        }
        _goon = null;
        _seller = null;
        _until = 0;
    }

    public static void Forget()
    {
        Leaving.Clear();
        _goon = null;
        _seller = null;
        _until = 0;
    }

    private static void Chase()
    {
        _chaseAgainAt = Time.time + 3f;
        _goon!.AttackEntity(_seller!.Cast<ICombatTargetable>(), false);
        MelonLogger.Msg($"The robber goes for the seller, {Vector3.Distance(_goon.transform.position, _seller.transform.position):F0} m away.");
    }

    private static void Clean()
    {
        for (int i = Leaving.Count - 1; i >= 0; i--)
        {
            var goon = Leaving[i];
            if (goon != null && goon.IsGoonSpawned && VipOrdersMod.AnyoneWithin(40f, goon.transform.position)) continue;
            if (goon != null && goon.IsGoonSpawned) goon.Despawn();
            Leaving.RemoveAt(i);
        }
    }
}
