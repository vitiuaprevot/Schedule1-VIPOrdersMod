using System;
using MelonLoader;
using UnityEngine.InputSystem;

namespace VipOrders;

/// <summary>Kept in the game folder, in UserData/MelonPreferences.cfg.</summary>
internal static class Settings
{
    private static MelonPreferences_Entry<bool>? _testKeys, _marker, _reminders;
    private static MelonPreferences_Entry<string>? _callOutKey;

    public static bool TestKeys => _testKeys?.Value ?? false;
    public static bool Marker => _marker?.Value ?? true;
    public static bool Reminders => _reminders?.Value ?? true;

    /// <summary>None if it's been turned off or isn't a key.</summary>
    public static Key CallOutKey { get; private set; } = Key.G;

    public static void Load()
    {
        var category = MelonPreferences.CreateCategory("VipOrders", "VIP Orders");
        _testKeys = category.CreateEntry("TestKeys", false, "Test keys", "The host can start test orders with F5 to F10.");
        _marker = category.CreateEntry("MapMarker", true, "Map marker", "Show the meetup on your map and compass.");
        _reminders = category.CreateEntry("Reminders", true, "Reminders", "Say when you're carrying the whole order, and when it's the last day.");
        _callOutKey = category.CreateEntry("CallOutKey", "G", "Call-out key", "Look at someone and press this to point them out to the other player. None turns it off.");
        if (Enum.TryParse<Key>(_callOutKey.Value, true, out var key) && Enum.IsDefined(typeof(Key), key)) CallOutKey = key;
        else MelonLogger.Warning($"There's no key called \"{_callOutKey.Value}\", so G points people out.");
    }
}
