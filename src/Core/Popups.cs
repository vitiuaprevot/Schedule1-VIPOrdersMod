using System;
using System.Globalization;

namespace VipOrders.Core;

/// <summary>What the pop-ups on the left say. The game cuts off anything past about 22 letters.</summary>
public static class Popups
{
    private const string Mod = "VIP Orders";

    public static readonly (string Title, string Text) Paused = ("VIP Orders paused", "Mod versions differ"),
        RobberGone = (Mod, "The robber got away"), GotItBack = (Mod, "Got your product back"), NoRoom = (Mod, "Free up a slot first"), NobodyThere = ("Look out", "Nobody to call out");

    public static (string Title, string Text) Carrying(string name) => (name, "You've got it all");
    public static readonly (string Title, string Text) HalfCarried = (Mod, "Enough for one client"), BonusClock = (Mod, "30 min left for bonus");
    public static (string Title, string Text) Bonus(int amount) => (Mod, $"Bonus: ${amount.ToString("N0", CultureInfo.InvariantCulture)}");
    public static (string Title, string Text) LastDay(string name) => (name, "Meet me by midnight");
    public static (string Title, string Text) Level(int from, int to) => (Mod, to > from ? $"Up to level {to}" : $"Down to level {to}");

    public static readonly (string Title, string Text) Stakeout = ("Fake meetup is set", "Watch from a distance");
    public static (string Title, string Text) InPlace(string name) => ("Stakeout", $"{name} is there");
    public static (string Title, string Text) CaughtRat(string name) => (Mod, $"{name} is the rat!");

    public static (string Title, string Text) PartyStarted(string host) => ($"{host}'s party", "It's on until 9pm");
    public static (string Title, string Text) WantsOrder(string name) => ("Party", $"{name} wants an order");
    public static readonly (string Title, string Text) CopComing = ("Watch the door", "A cop is coming over"), CopLeft = ("Party", "The cop walked off"), Raid = ("Police raid", "Get out of there!");

    public static readonly (string Title, string Text) FinishFirst = ("Test key", "Finish the real one"), AnswerFirst = ("Test key", "Say yes by text first"), NobodyWaiting = ("Test key", "Nobody's waiting"),
        NobodyHiding = ("Test key", "Nobody's hiding"), NoRobber = ("Test key", "There's no robber"), Followed = ("Test key", "Someone's behind you"), CantYet = ("Test key", "Can't do that yet");
    public static (string Title, string Text) TestRat(string name) => ("Test key", $"{name} is the rat");

    private const float NearClient = 60f;
    private static readonly string[] Ways = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    /// <param name="east">How far east of the client they are, or null without a meetup.</param>
    public static (string Title, string Text) CalledOut(bool cop, float? east, float? north)
    {
        var who = cop ? "Cop" : "Someone";
        if (east is not { } x || north is not { } z || MathF.Sqrt(x * x + z * z) is var metres && metres > NearClient) return ("Look out", $"{who}, on your map");
        var way = Ways[((int)MathF.Round(MathF.Atan2(x, z) / (MathF.PI / 4)) + 8) % 8];
        return ("Near the client", $"{who}, {metres:F0} m {way}");
    }

    /// <summary>The label on a call-out's map marker.</summary>
    public static string CalledOutBy(CallOut call) => $"{(call.Cop ? "Cop" : "Someone")}, called out by {call.Caller}";
}
