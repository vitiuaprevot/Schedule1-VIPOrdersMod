using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Police;
using S1API.Map;
using UnityEngine;
using UnityEngine.InputSystem;
using VipOrders.Core;

namespace VipOrders;

/// <summary>Pointing people out to the other player. Each player's game does its own pointing and its own map.</summary>
internal static class CallOuts
{
    private const string Marker = "vip_orders_callout_";
    private static CallOutBoard _board = new();
    private static readonly HashSet<string> Shown = new();

    /// <summary>Whether the key was just pressed while walking around, not in a menu or typing.</summary>
    public static bool Pressed =>
        Settings.CallOutKey is var key && key != Key.None && Keyboard.current is { } keys && keys[key].wasPressedThisFrame
        && !GameInput.IsTyping && PlayerCamera.Instance != null && PlayerCamera.Instance.ActiveUIElementCount == 0;

    /// <summary>Whoever the player is looking at, or null. Clients don't count: everyone knows where they are.</summary>
    public static CallOut? Point()
    {
        var eye = PlayerCamera.Instance.transform;
        var people = NPCManager.NPCRegistry.ToArray();
        var seen = new List<Seen>();
        for (int i = 0; i < people.Length; i++)
        {
            var npc = people[i];
            if (npc == null || !npc.isVisible || !npc.IsConscious || Voices.IsClient(npc.ID)) continue;
            var feet = npc.transform.position;
            if (Vector3.Distance(feet, eye.position) > 80f) continue;
            var chest = feet + Vector3.up * 1.2f;
            var head = feet + Vector3.up * 1.6f;
            seen.Add(new Seen(i, Vector3.Distance(chest, eye.position), Math.Min(Vector3.Angle(eye.forward, chest - eye.position), Vector3.Angle(eye.forward, head - eye.position)),
                Hideouts.Sees(eye.position, head) || Hideouts.Sees(eye.position, chest)));
        }
        if (Aim.Pick(seen) is not { } hit) return null;
        var at = people[hit].transform.position;
        return new CallOut(Guid.NewGuid().ToString("N")[..8], Player.Local.PlayerName, people[hit].TryCast<PoliceOfficer>() != null, at.x, at.y, at.z);
    }

    /// <summary>Puts it on this player's map. The pop-up to show, or null if it's been shown already.</summary>
    public static (string Title, string Text)? Show(CallOut call, Vector3? client)
    {
        if (!_board.Add(call, Time.unscaledTime)) return null;
        new MapPOIBuilder(Marker + call.Id).WithLabel(Popups.CalledOutBy(call)).WithPosition(new Vector3(call.X, call.Y, call.Z)).Build();
        Shown.Add(call.Id);
        return Popups.CalledOut(call.Cop, call.X - client?.x, call.Z - client?.z);
    }

    public static void Tick()
    {
        foreach (var id in _board.Expired(Time.unscaledTime))
        {
            MapPOIManager.Remove(Marker + id);
            Shown.Remove(id);
        }
    }

    public static void Forget()
    {
        foreach (var id in Shown) MapPOIManager.Remove(Marker + id);
        Shown.Clear();
        _board = new();
    }
}
