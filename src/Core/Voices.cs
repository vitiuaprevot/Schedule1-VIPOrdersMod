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
                "It's Otis! {amount} units, {wants}{but}. ${pay}, {days}. I'd come to you, but my knees have other plans." },
            new[] { "This is Otis. I want {amount} units, {wants}{but}. The price is ${pay}. The deadline is {days}." },
            ", and no {banned}",
            "I'll be here: {place}. 4pm to midnight. I'll be the one laughing at my own jokes.",
            "Beautiful. I'd tip you, but you'd fall over.", "You stood me up! My ex sends her regards.",
            "{last}! I laughed at a lamp post for an hour.", "At my age? I can't remember breakfast."),
        new Voice("vip_june", "June",
            new[] { "{amount} units. {wants}{but}. ${pay}. {days}. Yes or pass.",
                "June. {amount} units, {wants}{but}. ${pay}. {days}." },
            new[] { "Heyyy it's June!! Could I get {amount} units, {wants}{but}? I'll give you ${pay}! You have {days}, okay?!" },
            ". No {banned}",
            "{place}. 4pm to midnight. Don't be late.",
            "Good. We're done here.", "You missed it. That's noted.", "{last}.", "Irrelevant.")
    };

    /// <summary>People who only turn up at parties.</summary>
    public static readonly IReadOnlyList<Voice> Crowd = new[]
    {
        Goer("vip_party_1", "Kiki", "Yesss! You're a star!"), Goer("vip_party_2", "Bruno", "Big man. Respect."), Goer("vip_party_3", "Tasha", "Finally, thank you!"),
        Goer("vip_party_4", "Leon", "You just made my night."), Goer("vip_party_5", "Fran", "Ooh, lovely. Cheers!"), Goer("vip_party_6", "Moose", "Hell yeah, brother!")
    };

    private static Voice Goer(string id, string name, string paid) =>
        new(id, name, Array.Empty<string>(), Array.Empty<string>(), "", "", paid, "", "", "");

    public static Voice Get(string id) => Regulars.Concat(Crowd).FirstOrDefault(v => v.Id == id) ?? Stranger;

    public static bool IsClient(string id) => id == Stranger.Id || Regulars.Concat(Crowd).Any(v => v.Id == id);

    /// <summary>Who else is in on a job.</summary>
    /// <param name="away">Regulars who aren't buying now.</param>
    public static Voice Partner(Random rng, string lead, IReadOnlyCollection<string>? away = null)
    {
        var free = Regulars.Append(Stranger).Where(v => v.Id != lead && away?.Contains(v.Id) != true).ToList();
        if (free.Count == 0) return Stranger;
        return free[rng.Next(free.Count)];
    }

    /// <summary>A regular half the time, but never the one who ordered last.</summary>
    /// <param name="away">Regulars who aren't buying now.</param>
    public static Voice Pick(Random rng, string? lastRegular, IReadOnlyCollection<string>? away = null)
    {
        if (rng.Next(2) == 0) return Stranger;
        var free = Regulars.Where(v => v.Id != lastRegular && away?.Contains(v.Id) != true).ToList();
        if (free.Count == 0) return Stranger;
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

    // About a fake meetup. {when} and {place} are filled in. Stood up is the same as missing an order.
    private sealed record Shady(string Comes, string CantCome, string SawYou, string Cornered, string Turned, string CutOff);

    private static readonly Dictionary<string, Shady> Shadies = new()
    {
        [Marlow] = new("ooh ok. {when} then. {place}", "cant make it after all man, some other time", "oh hey there u are. wait thats it? i came out here for this?",
            "ok ok u got me. they said id go away for years man. what now", "ok. ill tell them whatever u want. pls dont tell anyone", "yeah. fair. bye man"),
        ["vip_dez"] = new("Yo, big? I'm there. {when}. {place}.", "Yo, can't make it. Another time.", "Yo, there you are! So where's the big thing? ...Nothing? Man.",
            "Yo. Okay. You saw them. They had me on a charge, what was I gonna do? So what now?", "Yo, deal. They'll hear what you want them to hear.", "Yo... yeah. I'd do the same."),
        ["vip_priya"] = new("Oh, how exciting! I'll be there {when}: {place}.", "I'm so sorry, I can't make it after all.", "Oh, there you are! Is that really all? I came all this way.",
            "Please, let me explain. They came to my work. I didn't know what to do. What happens now?", "Thank you. I'll tell them anything you like, I promise.", "I understand. I'm truly sorry."),
        ["vip_otis"] = new("At my age, big news is usually medical. {when}, {place}. I'll be there.", "Can't make it. My back has called a strike.", "There you are! That's it? I put on clean socks for this.",
            "Well. That's the worst surprise party I ever hosted. They leaned on me, and I lean easily. What now?", "A double agent, at my age! I'll need a hat.", "That's fair. You were the best part of my week."),
        ["vip_june"] = new("Fine. {when}. {place}.", "Not coming. Something came up.", "That's it? Don't waste my time.",
            "So you know. It was me or you, and I picked me. What do you want?", "Fine. I'll feed them whatever you say.", "Understood.")
    };

    /// <summary>A regular agrees to a fake meetup.</summary>
    /// <param name="tonight">Null for a test, which starts at once.</param>
    public static string Comes(string id, bool? tonight, string place)
    {
        var text = Shadies[id].Comes.Replace("{when}", tonight switch { true => "tonight at 6pm", false => "tomorrow at 6pm", _ => "right now" }).Replace("{place}", place);
        for (int i = 0; i < text.Length; i++) // {when} can start a sentence
            if (char.IsLetter(text[i]) && (i == 0 || i > 1 && ".!?".Contains(text[i - 2]) && text[i - 1] == ' ')) text = text[..i] + char.ToUpperInvariant(text[i]) + text[(i + 1)..];
        return Styled(Get(id), text);
    }

    /// <summary>When the police had nowhere to hide.</summary>
    public static string CantCome(string id) => Shadies[id].CantCome;

    /// <summary>When a player came too close.</summary>
    public static string SawYou(string id) => Shadies[id].SawYou;

    public static string Cornered(string id) => Shadies[id].Cornered;

    public static string Decided(string id, Word word) => word == Word.Turn ? Shadies[id].Turned : Shadies[id].CutOff;

    private static readonly string[] Rumours =
    {
        "Somebody you deal with is talking to the cops. If I were you I'd watch {who}. Set up a fake meeting and see who else comes.",
        "The cops know too much about you. My money's on {who}. Ask them to meet you, stay out of sight, and look for cops.",
        "You've got a rat. I don't trust {who}. Get them somewhere with a made-up story and see if police turn up."
    };

    /// <summary>The label on a fake meetup's map marker.</summary>
    public static string BaitMarker(Stakeout s) => $"Fake meetup: {Get(s.Contact).Name}, {Clock(s.From)}. Keep your distance";

    /// <summary>A time of day, such as 9pm or 8:15pm.</summary>
    internal static string Clock(int minute)
    {
        int time = minute % OrderBook.Day;
        return $"{(time / 60 + 11) % 12 + 1}{(time % 60 == 0 ? "" : $":{time % 60:D2}")}{(time < 720 ? "am" : "pm")}";
    }

    public static string Gossip(string teller, string suspect, Random rng) => Styled(Get(teller), Rumours[rng.Next(Rumours.Length)].Replace("{who}", Get(suspect).Name));

    // {when} and {place} are filled in. The list of what everyone wants follows the invitation.
    private sealed record Host(string Invite, string On, string Thanks, string Missed, string Raided, string Turn);

    private static readonly Dictionary<string, Host> Hosts = new()
    {
        [Marlow] = new("hey man im having a party {when}. {place}. bring stuff for everyone and well all pay u", "sweet. everyones gonna be so happy", "best night ever man. everyone chipped in extra for u", "nobody brought anything... we just sat there man", "cops!! everybody run", "oh its my turn. u got my {wants}?"),
        ["vip_dez"] = new("Yo! Party at my spot {when}! {place}. You're bringing the good stuff, everybody pays.", "Yo, that's what I'm talking about!", "Yo, what a night! Everybody threw in extra for you.", "Yo, nobody got anything! Everybody went home.", "Yo, it's a raid! Run!", "Yo, over here! Got my {wants}?"),
        ["vip_priya"] = new("I'm having a few friends over {when}: {place}. Would you bring something for everyone? They'll all pay, of course.", "Wonderful! I'll tell everyone.", "What a lovely evening! We all put in a little extra for you.", "We waited all evening. I'm a little sad, honestly.", "Oh no, police! Please, go!", "Hello! Would you have my {wants}?"),
        ["vip_otis"] = new("I'm throwing a party {when}. My doctor said no, so I didn't invite him. {place}. Bring something for everyone, we'll pay.", "Splendid. I'll try to stay awake past eight.", "Best party since my knees worked. We passed a hat around for you.", "All those people and one bowl of peanuts. That was my party.", "Police! I can't run, but you can!", "Young friend! Any {wants} for me?"),
        ["vip_june"] = new("Party {when}. {place}. Everyone wants something. Everyone pays.", "Good. Don't be late.", "Well done. There's extra in it for you.", "Nobody got anything. Not a good night.", "Police. Move.", "My turn. {wants}.")
    };

    /// <summary>The invitation, with everything the crew has to bring.</summary>
    public static string Invite(string id, bool now, string place, Guest[] guests, Func<string, string> effectName)
    {
        var line = Hosts[id].Invite.Replace("{when}", now ? "right now" : "tomorrow, 5pm to 9pm");
        if (place != "" && (line.Contains(". {place}") || line.Contains("! {place}"))) place = char.ToUpperInvariant(place[0]) + place[1..];
        var text = line.Replace("{place}", place);
        foreach (var g in guests)
            text += $"\n{Get(g.Contact).Name}: {g.Amount} x {And(g.Wanted.Select(effectName), "and")}{string.Concat(g.Banned.Select(b => $", no {effectName(b)}"))} (${g.Pay.ToString("N0", CultureInfo.InvariantCulture)})";
        return Styled(Get(id), text);
    }

    public static string PartyOn(string id) => Hosts[id].On;
    public static string PartyThanks(string id) => Hosts[id].Thanks;
    public static string PartyMissed(string id) => Hosts[id].Missed;
    public static string PartyExpired(string id) => Styled(Get(id), "Never mind the party, I found someone else.");
    public static string PartyHalf(string id) => Styled(Get(id), "Party's over. Not everyone got theirs, but thanks for coming.");
    /// <summary>When the players' versions didn't match all evening.</summary>
    public static string PartyMoved(string id) => Styled(Get(id), "Let's do the party tomorrow instead. Same place, 5pm to 9pm.");
    public static string PartyRaided(string id) => Hosts[id].Raided;

    /// <summary>What a guest says when they want their order.</summary>
    public static string MyTurn(string id, string[] wanted, Func<string, string> effectName) => Styled(Get(id), (Hosts.TryGetValue(id, out var host) ? host.Turn : "Hey! Got any {wants} left for me?").Replace("{wants}", And(wanted.Select(effectName), "and")));

    private static readonly string[] Dull = { "So... is anyone else coming?", "Is this it?", "I could be in bed.", "Are there snacks, at least?", "Nice... wall." },
        Fine = { "Good music, right?", "I love this song!", "Who invited you?", "I only came for the drinks.", "This is nice.", "How do you know the host?" },
        Wild = { "Best party ever!", "Turn it up!", "I can't feel my legs!", "Nobody's going home tonight!", "Woooo!", "This is my song!" },
        Scared = { "Cops!", "Run!", "Go, go, go!", "I was never here!", "Not again!" };

    /// <summary>What people say to each other at a party.</summary>
    public static string Chatter(string id, double hype, Random rng)
    {
        var lines = hype < 25 ? Dull : hype < 75 ? Fine : Wild;
        return Styled(Get(id), lines[rng.Next(lines.Length)]);
    }

    public static string Panic(string id, Random rng) => Styled(Get(id), Scared[rng.Next(Scared.Length)]);

    /// <summary>The label on a party's map marker.</summary>
    public static string PartyMarker(SharedParty p, bool now) => $"{Get(p.Host).Name}'s party, {(now ? $"until {Clock(p.Until)}" : $"from {Clock(p.From)}")}";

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

    public static string OfferExpired(string id) => Styled(Get(id), "Never mind, I found someone else.");
    public static string TooLate(string id) => Styled(Get(id), "Too late, I'm sorted.");
    public static string RobberFound(string id) => Styled(Get(id), "You found my friend. Forget it, we're gone.");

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
