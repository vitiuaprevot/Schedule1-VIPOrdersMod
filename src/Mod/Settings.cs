using MelonLoader;

namespace VipOrders;

/// <summary>Kept in the game folder, in UserData/MelonPreferences.cfg.</summary>
internal static class Settings
{
    private static MelonPreferences_Entry<bool>? _testKeys, _marker, _reminders;

    public static bool TestKeys => _testKeys?.Value ?? false;
    public static bool Marker => _marker?.Value ?? true;
    public static bool Reminders => _reminders?.Value ?? true;

    public static void Load()
    {
        var category = MelonPreferences.CreateCategory("VipOrders", "VIP Orders");
        _testKeys = category.CreateEntry("TestKeys", false, "Test keys", "The host can start test orders with F6 to F10.");
        _marker = category.CreateEntry("MapMarker", true, "Map marker", "Show the meetup on your map.");
        _reminders = category.CreateEntry("Reminders", true, "Reminders", "Say when you're carrying the whole order, and when it's the last day.");
    }
}
