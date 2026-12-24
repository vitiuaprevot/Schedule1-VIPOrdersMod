using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.Cartel;
using Il2CppScheduleOne.Combat;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;
using UnityEngine.AI;

namespace VipOrders;

/// <summary>One of the game's own thugs, hiding near a setup. Only the host controls them.</summary>
internal static class Robber
{
    public enum Fight { None, Going, Beaten, GotAway }

    private const float GetsAwayAfter = 90f, GetsAwayAt = 60f;

    private sealed class Leaver
    {
        public CartelGoon? Goon;
        public Vector3? To;
        public bool ToDoor;
        public float Until = Time.time + 90f;
    }

    private static readonly List<Leaver> Leaving = new();
    private static CartelGoon? _goon;
    private static Vector3 _spot;
    private static Player? _seller;
    private static float _until, _chaseAgainAt, _placedAt;

    /// <summary>Puts a robber near the client. False if none is free or there's nowhere to stand.</summary>
    public static bool Hide(Vector3 stand, System.Random rng)
    {
        Leave();
        var pool = Cartel.Instance == null ? null : Cartel.Instance.GoonPool;
        if (pool == null || pool.UnspawnedGoonCount == 0) return false;
        var place = Hideouts.Find(stand, 1, rng).FirstOrDefault();
        if (place.FromClient == 0) return false;
        _spot = new Vector3(place.X, place.Y, place.Z);
        _goon = pool.SpawnGoon(_spot);
        Hideouts.Wake(_goon); // the pool may hold one who was knocked out earlier
        _placedAt = Time.time;
        Hideouts.Log($"A robber is waiting at {_spot:F1}, {place.FromClient:F0} m from the client ({place.Cover}).");
        return _goon != null;
    }

    /// <summary>Call often before the handover. False once they've been knocked out.</summary>
    public static bool Hold(Vector3 stand)
    {
        if (_goon == null || !_goon.IsConscious) return false;
        Routine(_goon, false);
        Hideouts.KeepAt(_goon, _spot, stand, Time.time - _placedAt < 5f);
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
            Leave(_seller == null ? null : _seller.transform.position);
            return Fight.GotAway;
        }
        if (Time.time > _chaseAgainAt && !_goon.Behaviour.CombatBehaviour.Active) Chase();
        return Fight.Going;
    }

    public static bool Fighting => _until > 0;

    /// <summary>For the test key: where the robber is during a fight.</summary>
    public static Transform? Body => Fighting && _goon != null ? _goon.transform : null;

    /// <summary>For the test key: the robber before the handover.</summary>
    public static Transform? Hiding => !Fighting && _goon != null ? _goon.transform : null;

    /// <summary>For the test key. The same knockout as losing a fight.</summary>
    public static bool KnockOut()
    {
        if (_goon == null || !_goon.IsConscious) return false;
        _goon.Health.KnockOut();
        return true;
    }

    /// <summary>They walk to a building and go in, or are gone at once if nobody's near.</summary>
    /// <param name="from">Run away from here first, for one who got away.</param>
    public static void Leave(Vector3? from = null)
    {
        if (_goon != null)
        {
            SendOff(_goon, from);
        }
        _goon = null;
        _seller = null;
        _until = 0;
    }

    /// <inheritdoc cref="Leave"/>
    internal static void SendOff(CartelGoon goon, Vector3? from)
    {
        if (goon.Behaviour.CombatBehaviour.Active) goon.Behaviour.CombatBehaviour.Disable_Networked(null);
        var way = from is { } point ? WayOut(goon, point) : null;
        Leaving.Add(new Leaver { Goon = goon, To = way ?? Indoors.DoorFor(goon), ToDoor = way == null });
    }

    private static Vector3? WayOut(CartelGoon goon, Vector3 from)
    {
        var here = goon.transform.position;
        var away = here - from;
        away.y = 0;
        away = away.magnitude < 0.5f ? goon.transform.forward : away.normalized;
        foreach (int turn in new[] { 0, 40, -40, 80, -80, 130, -130 })
            if (NavMesh.SamplePosition(here + Quaternion.Euler(0, turn, 0) * away * 70f, out var hit, 12f, NavMesh.AllAreas)
                && goon.Movement.CanGetTo(hit.position, 2f)) return hit.position;
        return null;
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

    // Thugs have a daily routine, which would walk them out of hiding.
    internal static void Routine(CartelGoon goon, bool on)
    {
        var routine = goon.GetComponentInChildren<Il2CppScheduleOne.NPCs.NPCScheduleManager>(true);
        if (routine == null || routine.ScheduleEnabled == on) return;
        if (on) routine.EnableSchedule();
        else routine.DisableSchedule();
    }

    private static void Clean()
    {
        for (int i = Leaving.Count - 1; i >= 0; i--)
        {
            var leaver = Leaving[i];
            var goon = leaver.Goon;
            if (goon != null && goon.IsGoonSpawned && VipOrdersMod.AnyoneWithin(40f, goon.transform.position))
            {
                if (!goon.IsConscious) continue; // the game leaves people lying there too
                bool there = leaver.To is { } point && Vector3.Distance(goon.transform.position, point) < 3f;
                if (there && !leaver.ToDoor) (leaver.To, leaver.ToDoor, there) = (Indoors.DoorFor(goon), true, false);
                if (!there && Time.time < leaver.Until)
                {
                    if (leaver.To is { } to) goon.Movement.SetDestination(to);
                    continue;
                }
            }
            if (goon != null) Routine(goon, true);
            if (goon != null && goon.IsGoonSpawned) goon.Despawn();
            Leaving.RemoveAt(i);
        }
    }
}
