using System.Collections.Generic;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Map;
using Il2CppScheduleOne.Quests;
using Il2CppScheduleOne.UI.Compass;
using UnityEngine;

namespace VipOrders;

/// <summary>The markers the game uses for its own deals, on the map and the compass.</summary>
internal static class DealMarkers
{
    private static readonly List<GameObject> All = new();

    /// <returns>False if the game isn't ready for it yet.</returns>
    public static bool Add(Vector3 position, string label)
    {
        if (!NetworkSingleton<QuestManager>.InstanceExists || !Singleton<CompassManager>.InstanceExists) return false;
        var deal = NetworkSingleton<QuestManager>.Instance.ContractPrefab;
        var marker = Object.Instantiate(deal.PoIPrefab, position, Quaternion.identity);
        marker.name = "VipOrders.Marker";
        var poi = marker.GetComponent<POI>();
        poi.DefaultMainText = label;
        poi.SetMainText(label);
        if (poi.UI != null) poi.UpdatePosition();
        Singleton<CompassManager>.Instance.AddElement(marker.transform, deal.IconPrefab, true);
        All.Add(marker);
        return true;
    }

    public static void Clear()
    {
        foreach (var marker in All)
        {
            if (marker == null) continue;
            if (Singleton<CompassManager>.InstanceExists) Singleton<CompassManager>.Instance.RemoveElement(marker.transform, true);
            Object.Destroy(marker);
        }
        All.Clear();
    }
}
