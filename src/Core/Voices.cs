using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VipOrders.Core;

/// <summary>
/// One client's way of texting. Offers fill in {amount}, {wants}, {but}, {pay} and {days}; details fill in {place}.
/// {but} is <paramref name="But"/> with {banned} filled in, or nothing when no effect is banned.
/// </summary>
public sealed record Voice(string Id, string Name, string Offer, string But, string Details, string Paid, string Missed);

public static class Voices
{
    private const string Marlow = "vip_marlow";

    public static readonly Voice Stranger = new("vip_orders_client", "Unknown Number",
        "Need {amount} units that are {wants}{but}. ${pay} cash, in person. You've got {days}. You in?", ", no {banned}",
        "Find me here: {place}. Any day between 4pm and midnight.",
        "Pleasure doing business.", "You never showed. I'll go elsewhere.");

    public static readonly IReadOnlyList<Voice> Regulars = new[]
    {
        new Voice(Marlow, "Marlow",
            "hey its marlow. can u do {amount} units, {wants}{but}. ill pay ${pay}. need it in {days}", ", no {banned} tho",
            "ill be here: {place}. 4pm til midnight, any day",
            "ur the best", "waited for ages man. not cool"),
        new Voice("vip_dez", "Dez",
            "Yo! Dez here. {amount} units. {wants}{but}. ${pay}. {days}. Let's go!", ". No {banned}",
            "Yo, pull up: {place}. 4pm to midnight.",
            "Yo, that's the stuff!", "Yo, where were you? Forget it."),
        new Voice("vip_priya", "Priya",
            "Hi, it's Priya. Could you please make me {amount} units that are {wants}{but}? I can pay ${pay}, and I need them within {days}. Thank you!", ", with no {banned}, please",
            "Wonderful, thank you. I'll be waiting here: {place}. I'm there from 4pm to midnight.",
            "Thank you so much, this is perfect.", "I waited, but you never came. I'm rather disappointed."),
        new Voice("vip_otis", "Otis",
            "Otis here! After {amount} units, {wants}{but}. ${pay} for you, {days} to do it. My doctor said get more greens, so I'm paying in them.", ", and no {banned}",
            "I'll be here: {place}. 4pm to midnight. I'll be the one laughing at my own jokes.",
            "Beautiful. I'd tip you, but you'd fall over.", "You stood me up! My ex sends her regards."),
        new Voice("vip_june", "June",
            "{amount} units. {wants}{but}. ${pay}. {days}. Yes or pass.", ". No {banned}",
            "{place}. 4pm to midnight. Don't be late.",
            "Good. We're done here.", "You missed it. That's noted.")
    };

    public static Voice Get(string id) => Regulars.FirstOrDefault(v => v.Id == id) ?? Stranger;

    /// <summary>A regular half the time, but never the one who ordered last.</summary>
    public static Voice Pick(Random rng, string? lastRegular)
    {
        if (rng.Next(2) == 0) return Stranger;
        var free = Regulars.Where(v => v.Id != lastRegular).ToList();
        return free[rng.Next(free.Count)];
    }

    public static string Offer(Order order, Func<string, string> effectName)
    {
        var voice = Get(order.Contact);
        string but = order.Banned.Length == 0 ? "" : voice.But.Replace("{banned}", And(order.Banned.Select(effectName), "or"));
        return Styled(voice, voice.Offer
            .Replace("{amount}", order.Amount.ToString(CultureInfo.InvariantCulture))
            .Replace("{wants}", And(order.Wanted.Select(effectName), "and"))
            .Replace("{but}", but)
            .Replace("{pay}", order.Pay.ToString("N0", CultureInfo.InvariantCulture))
            .Replace("{days}", $"{order.Days} days"));
    }

    public static string Details(Order order, string place)
    {
        var voice = Get(order.Contact);
        return Styled(voice, voice.Details.Replace("{place}", place));
    }

    private static string Styled(Voice voice, string text) => voice.Id == Marlow ? text.ToLowerInvariant() : text;

    private static string And(IEnumerable<string> names, string word)
    {
        var list = names.ToList();
        return list.Count < 2 ? string.Concat(list) : $"{string.Join(", ", list.Take(list.Count - 1))} {word} {list[^1]}";
    }

    /// <summary>The label on the meetup's map marker.</summary>
    public static string Marker(SharedOrder order, Func<string, string> effectName) =>
        $"{Get(order.Contact).Name}: {order.Amount} x {string.Join(" + ", order.Wanted.Select(effectName))}"
        + string.Concat(order.Banned.Select(b => $", no {effectName(b)}"));
}
