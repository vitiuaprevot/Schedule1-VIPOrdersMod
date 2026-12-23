namespace VipOrders.Core;

/// <summary>What the pop-ups on the left say. The game cuts off anything past about 22 letters.</summary>
public static class Popups
{
    private const string Mod = "VIP Orders";

    public static readonly (string Title, string Text) Paused = ("VIP Orders paused", "Mod versions differ"),
        RobberGone = (Mod, "The robber got away"), GotItBack = (Mod, "Got your product back"), NoRoom = (Mod, "Free up a slot first");

    public static (string Title, string Text) Carrying(string name) => (name, "You've got it all");
    public static (string Title, string Text) LastDay(string name) => (name, "Meet me by midnight");
    public static (string Title, string Text) Level(int from, int to) => (Mod, to > from ? $"Up to level {to}" : $"Down to level {to}");
}
