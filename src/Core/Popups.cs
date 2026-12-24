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

    public static readonly (string Title, string Text) Stakeout = ("Fake meetup is set", "Watch from 15 m away"), StakeoutClose = ("Fake meetup over", "You got too close"),
        StakeoutQuiet = ("Fake meetup over", "You called out no cop"), StakeoutOff = ("Fake meetup is off", "Try again another time");
    public static (string Title, string Text) InPlace(string name, string key) => ($"{name} is there", key == "None" ? "Look out for cops" : $"See a cop? Press {key}");
    /// <param name="over">See <see cref="Stakeout.Over"/>.</param>
    public static (string Title, string Text) StakeoutOver(string over) => over.EndsWith(":close") ? StakeoutClose : over.EndsWith(":off") ? StakeoutOff : StakeoutQuiet;
    public static (string Title, string Text) CaughtRat(string name) => (Mod, $"{name} is the rat!");

    public static (string Title, string Text) PartyStarted(string host, int until) => ($"{host}'s party", $"It's on until {Voices.Clock(until)}");
    public static (string Title, string Text) WantsOrder(string name) => ("Party", $"{name} wants an order");
    public static readonly (string Title, string Text) CopComing = ("Watch the door", "A cop is coming over"), CopLeft = ("Party", "The cop walked off"), Raid = ("Police raid", "Get out of there!"),
        KeepServing = ("Keep the party going", "Serve people quickly"), GettingDull = ("People are bored", "Serve someone, quick"), FullHype = ("What a party!", "2 more want to buy");
    public static (string Title, string Text) WatchForCops(string key) => ("Watch out for cops", $"See one? Press {key}");

    public static readonly (string Title, string Text) FinishFirst = ("Test key", "Finish the real one"), AnswerFirst = ("Test key", "Say yes by text first"), NobodyWaiting = ("Test key", "Nobody's waiting"),
        NobodyHiding = ("Test key", "Nobody's hiding"), NoRobber = ("Test key", "There's no robber"), Followed = ("Test key", "He'll be here in 15 s"), NotFollowed = ("Test key", "No place to follow you"), CantYet = ("Test key", "Can't do that yet");
    public static (string Title, string Text) TestRat(string name) => ("Test key", $"{name} is the rat");

    public static readonly (string Title, string Text) RivalSelling = ("Rico's on your turf", "Go tell him to leave"), RivalRuns = ("Rico's running", "Corner him!"), RivalGuard = ("Rico brought muscle", "One of you chase Rico"),
        RivalSlipped = ("Rico got away", "He'll be back tomorrow");
    public static (string Title, string Text) RivalScared(int cash) => ("Rico's gone", $"He dropped ${cash.ToString("N0", CultureInfo.InvariantCulture)}");
    public static (string Title, string Text) RivalLost(string name) => (Mod, $"Rico took {name}");

    public static readonly (string Title, string Text) StashOpen = ("The stash is there", "Don't let guards see"), StashTake = ("Taking the stash", "Stay next to it"), StashSlow = ("Taking the stash", "A lookout speeds it up"),
        StashCover = ("Keep watch", "Your friend's on it"), GuardNear = ("Watch out", "A guard is close"), StashSpotted = ("They saw you!", "Grab it or run"), StashCalm = ("The guards calmed down", "Try again"),
        StashCarry = ("You've got the bag!", "Get 60 m away"), StashFriend = ("They've got the bag!", "Get out of there"), StashLost = ("The gang took it back", "Better luck next time"), StashGone = ("The stash is gone", "They moved it");
    public static (string Title, string Text) StashAway(int cash) => ("You got away!", $"Your cut: ${cash.ToString("N0", CultureInfo.InvariantCulture)}");

    public static readonly (string Title, string Text) HitStrikes = ("It's a hitman!", "Fight back or run!"), HitStrikesFriend = ("The hitman strikes!", "Go help your friend"), HitFound = ("Hitman spotted!", "No knife this time"),
        HitGaveUp = ("The hitman gave up", "You're safe for now"), HitWon = ("The hitman got you", "That was the job"), HitWonFriend = ("The hitman is gone", "Your friend is down"), HitSoon = ("Test key", "A hitman's on his way"), HitNoFriend = ("Test key", "Nobody else is here");
    public static readonly (string Title, string Text) HitRobbedFriend = ("The hitman is gone", "He robbed your friend");
    public static (string Title, string Text) HitRobbed(int cash) => ("The hitman got you", cash == 0 ? "You had no cash" : $"He took ${cash.ToString("N0", CultureInfo.InvariantCulture)}");
    public static (string Title, string Text) HitBeaten(int cash) => ("The hitman is down", $"You each get ${cash.ToString("N0", CultureInfo.InvariantCulture)}");

    private const float NearClient = 60f;
    private static readonly string[] Ways = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    /// <param name="east">How far east of the client they are, or null without a meetup.</param>
    /// <param name="myEast">How far east of this player they are.</param>
    public static (string Title, string Text) CalledOut(bool cop, float? east, float? north, float myEast, float myNorth)
    {
        bool near = east is { } x && north is { } z && MathF.Sqrt(x * x + z * z) <= NearClient;
        return near ? ("Near the client", Where(cop, east!.Value, north!.Value)) : ("From where you are", Where(cop, myEast, myNorth));
    }

    private static string Where(bool cop, float east, float north) =>
        $"{(cop ? "Cop" : "Shady guy")}, {MathF.Sqrt(east * east + north * north):F0} m {Ways[((int)MathF.Round(MathF.Atan2(east, north) / (MathF.PI / 4)) + 8) % 8]}";

    /// <summary>A call-out in the log.</summary>
    public static string CalledOutBy(CallOut call) => $"{(call.Cop ? "Cop" : "Shady guy")}, called out by {call.Caller}";
}
