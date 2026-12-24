using Il2CppScheduleOne.PlayerScripts;
using UnityEngine;

namespace VipOrders;

internal static class Whereabouts
{
    /// <summary>Where a player is. Someone in a car stays behind where they got in, as far as the game's own player is concerned, so then it's where the car is.</summary>
    public static Vector3 At(this Player player)
    {
        var car = player.CurrentVehicle;
        return car != null ? car.transform.position : player.transform.position;
    }
}
