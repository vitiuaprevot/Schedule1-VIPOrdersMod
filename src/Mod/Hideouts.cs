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
    // The shape of the world only: not people, and not invisible trigger zones.
    private static readonly int SeeThrough = LayerMask.GetMask("Glass", "TransparentFX");
    private static readonly int World = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player", "NPC", "Invisible");

    private const int Enough = 6;

    /// <summary>On for test orders only. In a normal game the log would give a sting away.</summary>
    public static bool Tell { get; set; }

    public static void Log(string text) { if (Tell) MelonLogger.Msg(text); }

    /// <summary>Gets someone back on their feet before they're needed again.</summary>
    public static void Wake(NPC? who)
    {
        if (who != null && !who.IsConscious) who.Health.Revive();
    }

    /// <summary>Keeps someone standing at their spot, watching the client, unless they're busy with something else.</summary>
    public static void KeepAt(NPC who, Vector3 spot, Vector3 watch, bool justPlaced)
    {
        if (!who.IsConscious || who.Avatar.Ragdolled || (!justPlaced && Busy(who))) return;
        float strayed = Vector3.Distance(who.transform.position, spot);
        // Leaving a building can put them back at its door, so they may need placing again at first.
        if (strayed > 6f && (justPlaced || !VipOrdersMod.AnyoneWithin(40f, who.transform.position))) who.Movement.Warp(spot);
        else if (strayed > 1.5f) who.Movement.SetDestination(spot);
        else who.Movement.FacePoint(watch, 0.5f);
    }

    // Their daily routine doesn't count, or it would walk them away from the spot.
    internal static bool Busy(NPC who) => who.Behaviour.activeBehaviour is { } doing && doing.TryCast<Il2CppScheduleOne.NPCs.Behaviour.ScheduleBehaviour>() == null;

    private static bool Joined(Vector3 from, Vector3 to)
    {
        var path = new NavMeshPath();
        return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
    }

    /// <summary>Walkable, outdoors, with room to stand, and with a way to walk from there to <paramref name="stand"/>.</summary>
    public static List<Place> Find(Vector3 stand, int count, System.Random rng)
    {
        Vector3? middle = NavMesh.SamplePosition(stand, out var ground, 3f, NavMesh.AllAreas) ? ground.position : null;
        var players = Player.PlayerList.ToArray().Where(p => p != null).Select(p => p.At()).ToList();
        var eye = stand + Vector3.up * 1.6f;
        var places = new List<Place>();
        // In a random order, stopping once there are enough good ones, so it doesn't make the game stutter.
        var tries = from metres in new[] { 18f, 23f, 28f, 33f } from step in Enumerable.Range(0, 24) orderby rng.Next() select (metres, angle: step * 15);
        foreach (var (metres, angle) in tries)
        {
            if (places.Count(p => p.Cover == Cover.Corner && p.FromPlayer > 0) >= Enough) break;
            var guess = stand + Quaternion.Euler(0, angle, 0) * Vector3.forward * metres;
            if (!NavMesh.SamplePosition(guess, out var hit, 3f, NavMesh.AllAreas)) continue;
            var spot = hit.position;
            if (Math.Abs(spot.y - stand.y) > 4f) continue;
            var head = spot + Vector3.up * 1.6f;
            if (Physics.Raycast(head, Vector3.up, 30f, World, QueryTriggerInteraction.Ignore)) continue; // indoors
            if (Physics.CheckSphere(spot + Vector3.up, 0.35f, World, QueryTriggerInteraction.Ignore)) continue; // inside something
            if (middle is { } to && !Joined(spot, to)) continue;
            var cover = Sees(eye, head) ? Cover.Open : SeenNearby(eye, head) ? Cover.Corner : Cover.Behind;
            float fromPlayer = players.Count == 0 ? 999f : players.Min(p => Vector3.Distance(p, spot) is var d && d < 80f && Sees(p + Vector3.up * 1.6f, head) ? 0f : d); // nobody may see them turn up
            places.Add(new Place(spot.x, spot.y, spot.z, Vector3.Distance(spot, stand), fromPlayer, cover));
        }
        var chosen = HidingPlaces.Choose(places.OrderBy(_ => rng.Next()), count);
        Log($"{places.Count} places to hide, {places.Count(p => p.Cover == Cover.Corner)} of them corners. Using {chosen.Count}.");
        return chosen;
    }

    /// <summary>Whether someone could stand there, outdoors.</summary>
    public static bool HasRoom(Vector3 spot) => !Physics.CheckSphere(spot + Vector3.up, 0.35f, World, QueryTriggerInteraction.Ignore)
        && !Physics.Raycast(spot + Vector3.up * 1.6f, Vector3.up, 30f, World, QueryTriggerInteraction.Ignore);

    /// <summary>Whether one can see the other. Wire fences and windows don't get in the way.</summary>
    public static bool Sees(Vector3 from, Vector3 to) => !Physics.Linecast(from, to, World & ~SeeThrough, QueryTriggerInteraction.Ignore);

    /// <summary>Whether nothing solid is in between, not even a fence.</summary>
    public static bool Open(Vector3 from, Vector3 to) => !Physics.Linecast(from, to, World, QueryTriggerInteraction.Ignore);

    private static bool SeenNearby(Vector3 eye, Vector3 head)
    {
        for (int angle = 0; angle < 360; angle += 45)
        {
            var step = head + Quaternion.Euler(0, angle, 0) * Vector3.forward * 3f;
            if (Sees(head, step) && Sees(eye, step)) return true;
        }
        return false;
    }
}
