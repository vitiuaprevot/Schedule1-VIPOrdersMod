using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.Map;
using S1API.Entities;
using UnityEngine;
using VipOrders.Core;
using GameNpc = Il2CppScheduleOne.NPCs.NPC;

namespace VipOrders;

/// <summary>
/// Keeps the mod's people inside ordinary buildings, the way the game does with its own, unless something has asked for them.
/// Everyone counts as idle until <see cref="BringOut"/>, and again after <see cref="Done"/>. Only the host moves them.
/// </summary>
internal static class Indoors
{
    private const float SeenFrom = 40f, Settle = 3f;

    private sealed class Idler
    {
        public float Since = Time.time, Metres = float.MaxValue, Closest = float.MaxValue, CloserAt = Time.time;
        public (NPCEnterableBuilding Building, int Door, Vector3 At)? To;
        public readonly HashSet<int> Tried = new();
    }

    private static readonly Dictionary<string, (Vector3 At, float Until)> Needed = new();
    private static readonly Dictionary<string, Idler> Idle = new();
    private static List<(NPCEnterableBuilding Building, int Door, Vector3 At)> _doors = new();

    public static void Forget()
    {
        Needed.Clear();
        Idle.Clear();
        _doors.Clear();
    }

    private static IEnumerable<(NPC Who, GameNpc Body)> Mine()
    {
        if (!NPC.CustomNpcsReady) yield break; // still being set up after loading
        foreach (var who in NPC.All.Where(n => n is VipContact or VipHitman or VipTail or VipRival).ToList())
            if (who.gameObject != null && who.gameObject.GetComponent<GameNpc>() is { } body) yield return (who, body);
    }

    /// <summary>Whether something needs them outside now.</summary>
    public static bool InUse(NPC who) => who.gameObject != null && who.gameObject.GetComponent<GameNpc>() is { } body && Needed.ContainsKey(body.ID);

    /// <summary>Puts them somewhere outside, on their feet, until <see cref="Done"/>.</summary>
    public static void BringOut(NPC who, Vector3 at)
    {
        if (who.gameObject == null || who.gameObject.GetComponent<GameNpc>() is not { } body) return;
        Needed[body.ID] = (at, Time.time + Settle);
        Idle.Remove(body.ID);
        Hideouts.Wake(body);
        if (body.isInBuilding) body.ExitBuilding();
        body.Movement.Stop();
        who.Movement.SpeedMultiplier = 1f;
        who.Movement.Warp(at);
    }

    /// <summary>For someone still on their way in: they stay out after all.</summary>
    /// <returns>False if they're indoors already.</returns>
    public static bool TurnBack(NPC who)
    {
        if (who.gameObject == null || who.gameObject.GetComponent<GameNpc>() is not { IsConscious: true, isInBuilding: false, isVisible: true } body) return false;
        Needed[body.ID] = (default, 0);
        Idle.Remove(body.ID);
        body.Movement.Stop();
        who.Movement.SpeedMultiplier = 1f;
        return true;
    }

    /// <summary>Nothing needs them any more, so they walk to a building, or are in one at once if nobody's near.</summary>
    public static void Done(NPC who)
    {
        if (who.gameObject != null && who.gameObject.GetComponent<GameNpc>() is { } body) Needed.Remove(body.ID);
    }

    /// <summary>Call often on the host's game.</summary>
    public static void Tick()
    {
        foreach (var (who, body) in Mine())
        {
            var id = body.ID;
            if (Needed.TryGetValue(id, out var needed))
            {
                // Leaving a building puts them at its door, sometimes a moment later.
                if (Time.time > needed.Until) continue;
                if (body.isInBuilding) body.ExitBuilding();
                if (Vector3.Distance(body.transform.position, needed.At) > 10f) who.Movement.Warp(needed.At);
                continue;
            }
            if (body.isInBuilding)
            {
                Idle.Remove(id);
                KeepHidden(body);
                continue;
            }
            if (!Idle.TryGetValue(id, out var idler)) Idle[id] = idler = new Idler();
            var here = body.transform.position;
            float metres = idler.To is { } to ? Vector3.Distance(here, to.At) : float.MaxValue;
            switch (GoingIn.Next(Time.time - idler.Since, VipOrdersMod.AnyoneWithin(SeenFrom, here), !body.IsConscious, Hideouts.Busy(body) || who.Dialogue.IsDialogueInProgress, metres))
            {
                case GoStep.GetUp:
                    Hideouts.Wake(body);
                    break;
                case GoStep.Enter when (idler.To ?? Nearest(here)) is { } way:
                    Hideouts.Wake(body);
                    body.Movement.Stop();
                    who.Movement.SpeedMultiplier = 1f;
                    body.EnterBuilding(null, way.Building.GUID.ToString(), way.Door);
                    break;
                case GoStep.Walk:
                    Walk(body, idler, here, metres);
                    break;
            }
        }
    }

    /// <summary>For the other player's game: S1API shows its characters again after they join.</summary>
    public static void TickGuest()
    {
        foreach (var (_, body) in Mine()) if (body.isInBuilding) KeepHidden(body);
    }

    private static void KeepHidden(GameNpc body)
    {
        if (body.isVisible) body.SetVisible(false);
        // Nobody answers the door: it would give away a hitman, and they have nothing to say.
        if (body.NPCData?.Interaction is { CanBeSummoned: true } door) door.CanBeSummoned = false;
    }

    private static void Walk(GameNpc body, Idler idler, Vector3 here, float metres)
    {
        if (metres < idler.Closest - 0.5f) { idler.Closest = metres; idler.CloserAt = Time.time; }
        if (idler.To is { } to && Time.time < idler.CloserAt + 8f)
        {
            if (!body.Movement.IsMoving) body.Movement.SetDestination(to.At);
            return;
        }
        // The first door, or another one if they can't get to the last.
        idler.To = WayFrom(body, idler.Tried);
        idler.Closest = float.MaxValue;
        idler.CloserAt = Time.time;
        if (idler.To is { } next) body.Movement.SetDestination(next.At);
    }

    private static (NPCEnterableBuilding Building, int Door, Vector3 At)? WayFrom(GameNpc body, HashSet<int> tried)
    {
        var here = body.transform.position;
        var players = Il2CppScheduleOne.PlayerScripts.Player.PlayerList.ToArray().Where(p => p != null).Select(p => p.At()).ToList();
        var doors = Doors();
        var ways = Enumerable.Range(0, doors.Count).Where(i => !tried.Contains(i))
            .Select(i => new WayIn(i, Vector3.Distance(here, doors[i].At), players.Count == 0 ? 999f : players.Min(p => Vector3.Distance(p, doors[i].At))));
        foreach (var way in GoingIn.Best(ways).Take(5))
        {
            tried.Add(way.Id);
            if (body.Movement.CanGetTo(doors[way.Id].At, 1.5f)) return doors[way.Id];
        }
        return null;
    }

    /// <summary>The door one of the game's own thugs would leave by.</summary>
    public static Vector3? DoorFor(GameNpc body) => WayFrom(body, new HashSet<int>())?.At;

    private static (NPCEnterableBuilding Building, int Door, Vector3 At)? Nearest(Vector3 here) =>
        Doors().OrderBy(d => Vector3.Distance(here, d.At)).Select(d => ((NPCEnterableBuilding, int, Vector3)?)d).FirstOrDefault();

    // Not the police station, whose officers get sent out, and nothing down in the sewer.
    private static List<(NPCEnterableBuilding Building, int Door, Vector3 At)> Doors()
    {
        if (_doors.Count > 0) return _doors;
        foreach (var building in Object.FindObjectsOfType<NPCEnterableBuilding>())
        {
            if (building.Doors == null || building.TryCast<PoliceStation>() != null) continue;
            for (int i = 0; i < building.Doors.Length; i++)
                if (building.Doors[i] != null && building.Doors[i].AccessPoint != null && building.Doors[i].AccessPoint.position.y > -2f) _doors.Add((building, i, building.Doors[i].AccessPoint.position));
        }
        return _doors;
    }
}
