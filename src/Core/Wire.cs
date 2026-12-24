using System;
using System.Linq;

namespace VipOrders.Core;

/// <summary>What everyone may know about the order. Deliberately doesn't say whether the client is a cop.</summary>
public sealed record SharedOrder(string Id, Stage Stage, string Contact, string[] Wanted, string[] Banned, int Amount, int Pay, string Spot, int Deadline, int Level = 1,
    string PartnerContact = "", string PartnerSpot = "", int BonusUntil = 0)
{
    public static SharedOrder From(Order o, Stage stage, int level = 1) => new(o.Id, stage, o.Contact, o.Wanted, o.Banned, o.Amount, o.Pay, o.Spot, o.Deadline, level,
        o.Partner?.Contact ?? "", o.Partner?.Spot ?? "", o.BonusUntil);

    public bool IsJob => PartnerContact != "";

    /// <summary>The order as each client still waiting sees it.</summary>
    public SharedOrder[] Each() => IsJob ? new[] { this, this with { Contact = PartnerContact, Spot = PartnerSpot } } : new[] { this };
}

/// <summary>The other player's answer to an offer.</summary>
public sealed record OfferReply(string OrderId, Word Word);

/// <summary>Turns messages between players into text and back. Anything unreadable becomes null.</summary>
public static class Wire
{
    public static string Write(SharedOrder o) =>
        Join(Text(o.Id), (int)o.Stage, Text(o.Contact), List(o.Wanted), List(o.Banned), o.Amount, o.Pay, Text(o.Spot), o.Deadline, o.Level, Text(o.PartnerContact), Text(o.PartnerSpot), o.BonusUntil);
    public static string Write(HandoverRequest r) => Join(Text(r.RequestId), Text(r.OrderId), Text(r.Seller), r.Units, List(r.Products), Text(r.Contact));
    public static string Write(HandoverResult r) => Join(Text(r.RequestId), Text(r.Seller), (int)r.Outcome, r.Units, r.Pay);

    public static string Write(Stakeout s) => Join(Text(s.Id), Text(s.Contact), Text(s.Spot), s.From, s.Until, Text(s.Caught), Text(s.Over));

    public static Stakeout? ReadStakeout(string? s) =>
        Split(s, 7, out var p) && int.TryParse(p[3], out var from) && int.TryParse(p[4], out var until)
            ? new Stakeout(Read(p[0]), Read(p[1]), Read(p[2]), from, until, Read(p[5]), Read(p[6])) : null;

    public static string Write(SharedParty p) =>
        Join(Text(p.Id), (int)p.Phase, Text(p.Host), Text(p.Spot), p.From, p.Until, Text(p.Up), p.Calls, Text(p.Raid), List(p.Guests.Select(Write).ToArray()), p.Hype, Text(p.Show));

    // Goes inside a list, so everything in it is escaped once more.
    private static string Write(Guest g) => Join(Text(g.Contact), List(g.Wanted), List(g.Banned), g.Amount, g.Pay, g.Served ? 1 : 0);

    public static SharedParty? ReadParty(string? s)
    {
        if (!Split(s, 12, out var p) || !int.TryParse(p[1], out var phase) || !Enum.IsDefined(typeof(Phase), phase) || !int.TryParse(p[4], out var from)
            || !int.TryParse(p[5], out var until) || !int.TryParse(p[7], out var calls) || !int.TryParse(p[10], out var hype)) return null;
        var guests = ReadList(p[9]).Select(ReadGuest).ToArray();
        return guests.Any(g => g == null) ? null : new SharedParty(Read(p[0]), (Phase)phase, Read(p[2]), Read(p[3]), from, until, Read(p[6]), calls, Read(p[8]), guests!, hype, Read(p[11]));
    }

    private static Guest? ReadGuest(string s) =>
        Split(s, 6, out var p) && int.TryParse(p[3], out var amount) && int.TryParse(p[4], out var pay)
            ? new Guest(Read(p[0]), ReadList(p[1]), ReadList(p[2]), amount, pay, p[5] == "1") : null;

    public static string Write(SharedRival r) => Join(Text(r.Id), Text(r.Customer), Text(r.Spot), r.From, r.Until, r.Test ? 1 : 0, r.Running ? 1 : 0, Text(r.Over), r.Cash);

    public static SharedRival? ReadRival(string? s) =>
        Split(s, 9, out var p) && int.TryParse(p[3], out var from) && int.TryParse(p[4], out var until) && int.TryParse(p[8], out var cash)
            ? new SharedRival(Read(p[0]), Read(p[1]), Read(p[2]), from, until, p[5] == "1", p[6] == "1", Read(p[7]), cash) : null;

    public static string Write(SharedHeist h) => Join(Text(h.Id), (int)h.Phase, Text(h.Teller), Text(h.Spot), h.From, h.Until, h.Progress, h.Alarm ? 1 : 0, Text(h.Carrier), Text(h.Over), Text(h.Product), h.Jars, h.Cash);

    public static SharedHeist? ReadHeist(string? s) =>
        Split(s, 13, out var p) && int.TryParse(p[1], out var phase) && Enum.IsDefined(typeof(Phase), phase) && int.TryParse(p[4], out var from) && int.TryParse(p[5], out var until)
        && int.TryParse(p[6], out var progress) && int.TryParse(p[11], out var jars) && int.TryParse(p[12], out var cash)
            ? new SharedHeist(Read(p[0]), (Phase)phase, Read(p[2]), Read(p[3]), from, until, progress, p[7] == "1", Read(p[8]), Read(p[9]), Read(p[10]), jars, cash) : null;

    public static string Write(SharedHit h) => Join(Text(h.Id), (int)h.Why, Text(h.By), h.Look, Text(h.Teller), Text(h.Target), h.Fighting ? 1 : 0, h.Found ? 1 : 0, Text(h.Over), h.Cash);

    public static SharedHit? ReadHit(string? s) =>
        Split(s, 10, out var p) && int.TryParse(p[1], out var why) && Enum.IsDefined(typeof(Grudge), why) && int.TryParse(p[3], out var look) && look >= 0 && look < Voices.HitLooks && int.TryParse(p[9], out var cash)
            ? new SharedHit(Read(p[0]), (Grudge)why, Read(p[2]), look, Read(p[4]), Read(p[5]), p[6] == "1", p[7] == "1", Read(p[8]), cash) : null;

    public static string Write(OfferReply r) => Join(Text(r.OrderId), (int)r.Word);

    // In centimetres, because decimals are written differently in some languages.
    public static string Write(CallOut c) => Join(Text(c.Id), Text(c.Caller), c.Cop ? 1 : 0, Cm(c.X), Cm(c.Y), Cm(c.Z));
    private static int Cm(float metres) => (int)MathF.Round(metres * 100f);

    public static CallOut? ReadCallOut(string? s) =>
        Split(s, 6, out var p) && int.TryParse(p[2], out var cop) && int.TryParse(p[3], out var x) && int.TryParse(p[4], out var y) && int.TryParse(p[5], out var z)
            ? new CallOut(Read(p[0]), Read(p[1]), cop == 1, x / 100f, y / 100f, z / 100f) : null;

    public static OfferReply? ReadReply(string? s) =>
        Split(s, 2, out var p) && int.TryParse(p[1], out var word) && Enum.IsDefined(typeof(Word), word) ? new OfferReply(Read(p[0]), (Word)word) : null;

    public static SharedOrder? ReadOrder(string? s) =>
        Split(s, 13, out var p) && int.TryParse(p[1], out var stage) && Enum.IsDefined(typeof(Stage), stage)
        && int.TryParse(p[5], out var amount) && int.TryParse(p[6], out var pay) && int.TryParse(p[8], out var deadline) && int.TryParse(p[9], out var level) && int.TryParse(p[12], out var bonus)
            ? new SharedOrder(Read(p[0]), (Stage)stage, Read(p[2]), ReadList(p[3]), ReadList(p[4]), amount, pay, Read(p[7]), deadline, level, Read(p[10]), Read(p[11]), bonus) : null;

    public static HandoverRequest? ReadRequest(string? s) =>
        Split(s, 6, out var p) && int.TryParse(p[3], out var units)
            ? new HandoverRequest(Read(p[0]), Read(p[1]), Read(p[2]), units, ReadList(p[4]), Read(p[5])) : null;

    public static HandoverResult? ReadResult(string? s) =>
        Split(s, 5, out var p) && int.TryParse(p[2], out var outcome) && Enum.IsDefined(typeof(Outcome), outcome)
        && int.TryParse(p[3], out var units) && int.TryParse(p[4], out var pay)
            ? new HandoverResult(Read(p[0]), Read(p[1]), (Outcome)outcome, units, pay) : null;

    private static string Join(params object[] parts) => string.Join("|", parts);
    private static string Text(string s) => Uri.EscapeDataString(s);
    private static string List(string[] items) => string.Join(",", items.Select(Text));
    private static string Read(string s) => Uri.UnescapeDataString(s);
    private static string[] ReadList(string s) => s.Length == 0 ? Array.Empty<string>() : s.Split(',').Select(Read).ToArray();

    private static bool Split(string? s, int count, out string[] parts)
    {
        parts = (s ?? "").Split('|');
        return parts.Length == count && parts[0].Length > 0;
    }
}
