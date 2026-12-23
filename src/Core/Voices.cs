using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VipOrders.Core;

/// <summary>
/// One client's way of texting. Offers fill in {amount}, {wants}, {but}, {pay} and {days}; details fill in {place}; Recall fills in {last}.
/// {but} is <paramref name="But"/> with {banned} filled in, or nothing when no effect is banned.
/// OddOffers don't sound like them: often a cop, sometimes just a strange day.
/// </summary>
public sealed record Voice(string Id, string Name, string[] Offers, string[] OddOffers, string But, string Details, string Paid, string Missed,
    string Recall, string Dodge);

public static class Voices
{
    private const string Marlow = "vip_marlow";

    public static readonly Voice Stranger = new("vip_orders_client", "Unknown Number",
        new[]
        {
            "Need {amount} units that are {wants}{but}. ${pay} cash, in person. You've got {days}. You in?",
            "yo heard you got the good stuff. {amount} of em, gotta be {wants}{but}. ${pay} when we link. {days} max",
            "You the plug? Want {amount}, {wants}{but}. I got ${pay} for it. {days}."
        },
        new[]
        {
            "Good evening. I wish to purchase {amount} units of narcotics which are {wants}{but}. I will pay ${pay}. Please deliver within {days}.",
            "Hello fellow dealer. I require {amount} doses of dope, {wants}{but}. The fee is ${pay}. You have {days}. That is lit.",
            "What is up, my home boy. One order of {amount} marijuanas, {wants}{but}. ${pay} in legal tender, {days}."
        },
        ", no {banned}",
        "Find me here: {place}. Any day between 4pm and midnight.",
        "Pleasure doing business.", "You never showed. I'll go elsewhere.", "{last} sent me.", "A friend. Does it matter?");

    public static readonly IReadOnlyList<Voice> Regulars = new[]
    {
        new Voice(Marlow, "Marlow",
            new[] { "hey its marlow. can u do {amount} units, {wants}{but}. ill pay ${pay}. need it in {days}",
                "marlow again. {amount} units pls, {wants}{but}. ${pay}. {days} ok?" },
            new[] { "Hello, this is Marlow. I need {amount} units, {wants}{but}. I will pay ${pay} within {days}." },
            ", no {banned} tho",
            "ill be here: {place}. 4pm til midnight, any day",
            "ur the best", "waited for ages man. not cool", "it was {last} right? was good", "lol dont remember. i was out of it"),
        new Voice("vip_dez", "Dez",
            new[] { "Yo! Dez here. {amount} units. {wants}{but}. ${pay}. {days}. Let's go!",
                "Yo yo, it's Dez! {amount} units, {wants}{but}. ${pay} in my hand. {days}!" },
            new[] { "Hello. Dez speaking. I would like {amount} units, {wants}{but}. Payment is ${pay}. Timeframe: {days}." },
            ". No {banned}",
            "Yo, pull up: {place}. 4pm to midnight.",
            "Yo, that's the stuff!", "Yo, where were you? Forget it.", "Yo, {last}! How could I forget?", "Yo, why the quiz? You in or not?"),
        new Voice("vip_priya", "Priya",
            new[] { "Hi, it's Priya. Could you please make me {amount} units that are {wants}{but}? I can pay ${pay}, and I need them within {days}. Thank you!",
                "Hi, Priya here. I'd love {amount} units that are {wants}{but}, please. I have ${pay} for you. Would {days} be enough? Thank you!" },
            new[] { "its priya. {amount} units, {wants}{but}. ${pay}. {days}. hurry up" },
            ", with no {banned}, please",
            "Wonderful, thank you. I'll be waiting here: {place}. I'm there from 4pm to midnight.",
            "Thank you so much, this is perfect.", "I waited, but you never came. I'm rather disappointed.",
            "It was {last}, and it was lovely, thank you.", "I'm sorry, I really don't recall."),
        new Voice("vip_otis", "Otis",
            new[] { "Otis here! After {amount} units, {wants}{but}. ${pay} for you, {days} to do it. My doctor said get more greens, so I'm paying in them.",
                "It's Otis! {amount} units, {wants}{but}. ${pay}, {days}. Don't rush, I'm at the age where waiting counts as a hobby." },
            new[] { "This is Otis. I want {amount} units, {wants}{but}. The price is ${pay}. The deadline is {days}." },
            ", and no {banned}",
            "I'll be here: {place}. 4pm to midnight. I'll be the one laughing at my own jokes.",
            "Beautiful. I'd tip you, but you'd fall over.", "You stood me up! My ex sends her regards.",
            "{last}! I laughed at a lamp post for an hour.", "At my age? I can't remember breakfast."),
        new Voice("vip_june", "June",
            new[] { "{amount} units. {wants}{but}. ${pay}. {days}. Yes or pass.",
                "June. {amount} units, {wants}{but}. ${pay}. {days}." },
            new[] { "Heyyy it's June!! Could I get {amount} units, {wants}{but}? I'll give you ${pay}! You have {days}, take your time!" },
            ". No {banned}",
            "{place}. 4pm to midnight. Don't be late.",
            "Good. We're done here.", "You missed it. That's noted.", "{last}.", "Irrelevant.")
    };

    public static Voice Get(string id) => Regulars.FirstOrDefault(v => v.Id == id) ?? Stranger;

    public static bool IsClient(string id) => id == Stranger.Id || Regulars.Any(v => v.Id == id);

    /// <summary>Who else is in on a job.</summary>
    public static Voice Partner(Random rng, string lead)
    {
        var free = Regulars.Append(Stranger).Where(v => v.Id != lead).ToList();
        return free[rng.Next(free.Count)];
    }

    /// <summary>A regular half the time, but never the one who ordered last.</summary>
    public static Voice Pick(Random rng, string? lastRegular)
    {
        if (rng.Next(2) == 0) return Stranger;
        var free = Regulars.Where(v => v.Id != lastRegular).ToList();
        return free[rng.Next(free.Count)];
    }

    public static string Offer(Order order, Func<string, string> effectName, Random rng)
    {
        var voice = Get(order.Contact);
        string but = order.Banned.Length == 0 ? "" : voice.But.Replace("{banned}", And(order.Banned.Select(effectName), "or"));
        var offers = order.Odd ? voice.OddOffers : voice.Offers;
        bool job = order.Partner != null;
        string Money(int amount) => amount.ToString("N0", CultureInfo.InvariantCulture);
        var text = offers[rng.Next(offers.Length)]
            .Replace("{amount}", (job ? order.Amount * 2 : order.Amount).ToString(CultureInfo.InvariantCulture))
            .Replace("{wants}", And(order.Wanted.Select(effectName), "and"))
            .Replace("{but}", but)
            .Replace("{pay}", Money(job ? order.Pay * 2 : order.Pay))
            .Replace("{days}", order.Days == 1 ? "1 day" : $"{order.Days} days");
        if (job && !".!?".Contains(text[^1])) text += ".";
        if (order.Days == 1) text += (".!?".Contains(text[^1]) ? "" : ".") + " It's a rush: midnight tomorrow at the latest, so the price is up by half.";
        if (job) text += $" It's two drops, {order.Amount} each: me and {Friend(order.Partner!.Contact)}. Do both within {OrderBook.BonusLasts} minutes of each other and there's ${Money(order.Pay)} extra.";
        return order.Odd ? text : Styled(voice, text);
    }

    // Yes, no, and goodbye. {pay} is the new price.
    private static readonly Dictionary<string, (string Yes, string No, string Bye)> Haggles = new()
    {
        ["vip_orders_client"] = ("Fine. ${pay}. That's my last offer.", "No. The price is the price.", "Forget it. I know other people."),
        [Marlow] = ("ok ok ${pay}. ur killing me", "cant do more man, thats all i got", "nah too much. ill ask someone else"),
        ["vip_dez"] = ("Yo, you're cold! ${pay}. Deal?", "Yo, no way. Same price.", "Yo, I'm out. Peace!"),
        ["vip_priya"] = ("All right, I can stretch to ${pay}. Is that okay?", "I'm sorry, I really can't go any higher.", "That's too much for me, I'm afraid. Never mind, thank you."),
        ["vip_otis"] = ("${pay}, and my wallet just wrote its will.", "Any more and I'd have to sell the good teeth.", "At those prices I'll take up knitting. Bye!"),
        ["vip_june"] = ("${pay}. Don't push it.", "No. Take it or leave it.", "Greedy. We're done.")
    };

    /// <summary>What they say when the crew asks for more.</summary>
    public static string Haggled(Order order, Answered answer)
    {
        var (yes, no, bye) = Haggles[Get(order.Contact).Id];
        int pay = order.Partner == null ? order.Pay : order.Pay * 2;
        return Styled(Get(order.Contact), (answer switch { Answered.Raised => yes, Answered.Walked => bye, _ => no }).Replace("{pay}", pay.ToString("N0", CultureInfo.InvariantCulture)));
    }

    /// <summary>After enough good deals.</summary>
    public static string Trusts(string id) => Styled(Get(id), id switch
    {
        "vip_dez" => "Yo, you always come through! I'm paying extra from now on.",
        "vip_priya" => "You've been so reliable. I'd like to pay you a little more from now on.",
        "vip_otis" => "You never let me down, unlike my knees. I'll pay a bit extra from now on.",
        "vip_june" => "You're reliable. I pay more for that.",
        _ => "You never let me down. I'll pay a bit extra from now on."
    });

    private static readonly string[] Warnings =
    {
        "Heads up, someone's been asking around about you. Be careful who you meet this week.",
        "I've got a bad feeling about whoever's texting you. Look around before you hand anything over.",
        "Word is someone's setting a trap. Might be nothing, but watch your back."
    };

    /// <summary>From a regular who trusts the crew, about somebody else's order.</summary>
    public static string Warning(string id, Random rng) => Styled(Get(id), Warnings[rng.Next(Warnings.Length)]);

    private static string Friend(string id) => id == Stranger.Id ? "a friend of mine" : Get(id).Name;

    /// <param name="partnerPlace">Where the other client in a job is.</param>
    public static string Details(Order order, string place, string? partnerPlace = null)
    {
        var voice = Get(order.Contact);
        return Styled(voice, voice.Details.Replace("{place}", place)
            + (order.Partner is { } partner && partnerPlace != null ? $" And {Friend(partner.Contact)} will be here: {partnerPlace}." : ""));
    }

    internal static string Styled(Voice voice, string text) => voice.Id == Marlow ? text.ToLowerInvariant() : text;

    internal static string And(IEnumerable<string> names, string word)
    {
        var list = names.ToList();
        return list.Count < 2 ? string.Concat(list) : $"{string.Join(", ", list.Take(list.Count - 1))} {word} {list[^1]}";
    }

    /// <summary>The label on the meetup's map marker.</summary>
    public static string Marker(SharedOrder order, Func<string, string> effectName) =>
        $"{Get(order.Contact).Name}: {order.Amount} x {string.Join(" + ", order.Wanted.Select(effectName))}"
        + string.Concat(order.Banned.Select(b => $", no {effectName(b)}"));

    public static string NewPlace(string id, string place) => Styled(Get(id), $"Change of plan. Meet me here instead: {place}.");

    /// <summary>From the client who's left once the one who set up the job is gone.</summary>
    public static string StillWaiting(string id, string place) => Styled(Get(id), $"I'm the other drop. I'm still waiting here: {place}.");

    /// <summary>After the crew calls it off. This is how they find out whether they were right.</summary>
    public static string CalledOff(Order order) => order.Trap()?.Kind switch
    {
        Kind.Sting => "All units, stand down. They're not coming. ...Wrong chat.",
        Kind.Setup => "Go home, bro, they're not coming. No easy money tonight. ...Wrong chat.",
        _ => Styled(Get(order.Contact), "Seriously? I was legit. That's the last time I wait around for you.")
    };

    /// <summary>When nobody turned up before the deadline.</summary>
    public static string Missed(Order order) => order.Trap() == null ? Get(order.Contact).Missed : CalledOff(order);

    public static string AfterTail(string id, TailEnd end) => Styled(Get(id), end switch
    {
        TailEnd.Lost => "Someone followed you after our deal. Looks like you lost them. Nice.",
        TailEnd.LedHome => "Someone followed you after our deal, right to your place. The cops will be watching your next few orders.",
        _ => "Someone followed you after our deal, but they gave up."
    });
}
