using System;
using System.Collections.Generic;

namespace VipOrders.Core;

/// <summary>What people say about the rival dealer and the stash.</summary>
public static partial class Voices
{
    public const string RivalName = "Rico";

    // {who} is the regular he's after, {when} and {place} are filled in. Left: he scared off. Won: the customer went to him. Back: they're fed up with him.
    private sealed record Street(string Tip, string Left, string Won, string Back, string Stash, string On, string GotIt, string Lost, string Gone);

    private static readonly Dictionary<string, Street> Streets = new()
    {
        [Marlow] = new("hey man, theres this guy rico selling to {who} now. hes here {when}: {place}. maybe go tell him to leave?", "that rico guy just ran past me lol. so are we good again?", "sorry man, rico does it cheaper. im gonna try his stuff for a bit",
            "ricos stuff was terrible. can i come back?", "dude i know where a gang keeps their stuff. {place}, {when}. two guards. one of u watches, one grabs it?", "ok be careful. stay behind them", "no way u actually did it", "aw man. well at least ur alive", "they moved it man. shouldve gone sooner"),
        ["vip_dez"] = new("Yo, some clown called Rico is selling to {who}! He's here {when}: {place}. Go run him off!", "Yo, I heard you ran Rico out of town! I'm back with you.", "Yo, no hard feelings, but Rico's cheaper.",
            "Yo, Rico sold me oregano. You got me back, right?", "Yo, I know where a gang stashes their product! {place}, {when}. Two guards. One keeps watch, one grabs the bag.", "Yo, let's go! Don't let them see you.", "Yo, you're legends!", "Yo, they got you? Next time.", "Yo, too slow. They moved it."),
        ["vip_priya"] = new("I thought you should know that a man called Rico is selling to {who}. You'll find him here {when}: {place}. Perhaps ask him to stop?", "Rico is gone, thank goodness. I'd much rather buy from you.", "I'm so sorry, but Rico offered me a better price.",
            "Rico was dreadful. May I please come back?", "I overheard something. A gang keeps its product here: {place}. It's there {when}, with two guards. One of you could keep watch while the other takes it.", "Please be careful, both of you.", "You really did it! I'm so relieved you're safe.", "Oh dear. I'm just glad you're alive.", "I'm afraid they've moved it already."),
        ["vip_otis"] = new("There's a fellow named Rico selling to {who}. Hair like a wet otter. He's here {when}: {place}. Go and ruin his evening.", "I saw Rico running. At his age! I'm yours again.", "Rico's cheaper, and so am I. Sorry!",
            "Rico's stuff tasted like my garage. Take me back?", "My bridge partner's nephew guards a stash. {place}, {when}, him and one other. One of you watches, one grabs. I'd help, but my knees squeak.", "Off you go, then. Tiptoe.", "You did it! I'll act surprised at bridge.", "Well, you gave them some exercise.", "They've moved it. Even I would've been quicker."),
        ["vip_june"] = new("Rico. New dealer. He's taking {who} from you. {place}, {when}. Deal with it.", "Rico's gone. Good. Business as usual.", "Rico's cheaper. It's nothing personal.",
            "Rico was a mistake. I'm back.", "A gang's stash. {place}, {when}. Two guards. One watches, one takes it.", "Don't get seen.", "Impressive.", "Sloppy.", "They moved it. You were late.")
    };

    private static string Fill(string id, string line, bool? today, string hours, string place) =>
        Styled(Get(id), Sentences(line.Replace("{when}", today switch { true => "today, " + hours, false => "tomorrow, " + hours, _ => "right now" }).Replace("{place}", place)));

    /// <summary>A regular tells the crew about the rival.</summary>
    /// <param name="today">Null for a test, which starts at once.</param>
    public static string RivalTip(string teller, string customer, string place, bool? today) => Fill(teller, Streets[teller].Tip.Replace("{who}", Get(customer).Name), today, "4pm to 9pm", place);
    /// <summary>From the customer, once he's been scared off.</summary>
    public static string RivalLeft(string id) => Streets[id].Left;
    /// <summary>From the customer, when nobody stopped him.</summary>
    public static string RivalWon(string id) => Streets[id].Won;
    public static string CameBack(string id) => Streets[id].Back;

    public static string StashTip(string id, string place, bool? today) => Fill(id, Streets[id].Stash, today, "5pm to 9pm", place);
    public static string StashOn(string id) => Streets[id].On;
    public static string StashWon(string id) => Streets[id].GotIt;
    public static string StashLost(string id) => Streets[id].Lost;
    public static string StashGone(string id) => Streets[id].Gone;

    private static readonly string[] Pitches = { "Best prices in town!", "Forget those other two. Buy from Rico!", "Fresh stuff, half price!", "Psst. You buying?" },
        Runs = { "You can't tell me what to do!", "Get away from me!", "You'll never catch Rico!", "Leave me alone!" }, Shaky = { "Okay, okay! Easy!", "Come on, I'm just working!", "Don't hurt me!" };

    public static string RivalPitch(Random rng) => Pitches[rng.Next(Pitches.Length)];
    /// <param name="nerve">See <see cref="Chase.Nerve"/>.</param>
    public static string RivalRuns(double nerve, Random rng) => nerve < 0.6 ? Shaky[rng.Next(Shaky.Length)] : Runs[rng.Next(Runs.Length)];
    public const string RivalGivesUp = "All right! All right! They're yours. I'm gone!", RivalLaughs = "Ha! Too slow!";

    public static string RivalMarker(SharedRival r) => $"{RivalName}, selling to {Get(r.Customer).Name}, 4pm to 9pm";
    public static string StashMarker(SharedHeist h, bool now) => $"The gang's stash, {(now ? $"until {Clock(h.Until)}" : $"from {Clock(h.From)}")}";

    // {why} is who sent him, {who} the one he's after, {look} what he looks like and {key} the call-out key.
    private static readonly Dictionary<string, (string Warning, string Beaten, string Gone)> Hitmen = new()
    {
        [Marlow] = ("dude this is bad. {why} sent a hitman after {who}. {look}. hes following them right now. look at him and press {key} so he cant sneak up", "u knocked out a hitman?? ur insane man", "phew. i think that hitman went home"),
        ["vip_dez"] = ("Yo, serious one! {why} sent a hitman after {who}! {look}. He's following them right now. Look at him and press {key} before he sneaks up!", "Yo, you dropped a hitman! Legends!", "Yo, that hitman bailed."),
        ["vip_priya"] = ("Please be careful! I heard that {why} sent a hitman after {who}. {look}. He's following them right now. Look at him and press {key}, so he can't sneak up.", "You beat him? Oh, thank goodness.", "I think the hitman has left. Please stay safe."),
        ["vip_otis"] = ("Don't panic, but {why} sent a hitman after {who}. {look}. He's following them right now. Look at him and press {key}, it ruins the surprise.", "You flattened a hitman! I once flattened a cake.", "Your hitman went home. It must've been bedtime."),
        ["vip_june"] = ("Hitman. {why} sent him after {who}. {look}. He's following them now. Look at him, press {key}. No surprise, no knife.", "Clean work.", "The hitman's gone. For now.")
    };

    private static readonly string[] Looks = { "Guy in a red cap and a green shirt", "Bald guy with sunglasses and a grey jacket", "Woman in a yellow beanie and a blue shirt" };
    public const int HitLooks = 3;
    public static string HitLook(int look) => Looks[look];

    /// <param name="you">The one being told is the one he's after.</param>
    /// <param name="by">The regular who sent him, for a rat.</param>
    public static string HitWarning(string teller, Grudge why, int look, bool you, string key, string by)
    {
        var line = Hitmen[teller].Warning;
        if (key == "None" && line.IndexOf("ook at him", StringComparison.Ordinal) is > 1 and var from) line = line[..(from - 1)].TrimEnd(); // call-outs are off
        if (look == 2) line = line.Replace("He's", "She's").Replace("hes ", "shes ").Replace("so he ", "so she ").Replace("before he ", "before she ").Replace("at him", "at her").Replace("sent him", "sent her");
        if (you) line = line.Replace("following them", "following you");
        var boss = why switch { Grudge.Rico => RivalName, Grudge.Stash => "the gang you robbed", Grudge.Rat when by != "" => Get(by).Name, _ => "someone you let down" };
        return Styled(Get(teller), Sentences(line.Replace("{why}", boss).Replace("{who}", you ? "you" : "your friend").Replace("{look}", Looks[look]).Replace("{key}", key)));
    }

    public static string HitBeaten(string teller) => Hitmen[teller].Beaten;
    public static string HitGone(string teller) => Hitmen[teller].Gone;

    /// <summary>A capital at the start and after each full stop, for a place's name.</summary>
    private static string Sentences(string text)
    {
        for (int i = 0; i < text.Length; i++)
            if (char.IsLetter(text[i]) && (i == 0 || i > 1 && ".!?".Contains(text[i - 2]) && text[i - 1] == ' ')) text = text[..i] + char.ToUpperInvariant(text[i]) + text[(i + 1)..];
        return text;
    }
}
