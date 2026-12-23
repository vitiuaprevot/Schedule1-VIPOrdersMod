using System;

namespace VipOrders.Core;

/// <summary>What everyone may know about the order. Deliberately has no "is a cop" field.</summary>
public sealed record SharedOrder(string Id, Stage Stage, int Amount, int Pay);

public static class Wire
{
    public static string Write(SharedOrder o) => $"{o.Id}|{(int)o.Stage}|{o.Amount}|{o.Pay}";
    public static string Write(HandoverRequest r) => $"{r.RequestId}|{r.OrderId}|{r.Seller}|{r.Units}";
    public static string Write(HandoverResult r) => $"{r.RequestId}|{r.Seller}|{(int)r.Outcome}|{r.Units}|{r.Pay}";

    public static SharedOrder? ReadOrder(string? s) =>
        Split(s, 4, out var p) && int.TryParse(p[1], out var stage) && Enum.IsDefined(typeof(Stage), stage)
        && int.TryParse(p[2], out var amount) && int.TryParse(p[3], out var pay)
            ? new SharedOrder(p[0], (Stage)stage, amount, pay) : null;

    public static HandoverRequest? ReadRequest(string? s) =>
        Split(s, 4, out var p) && int.TryParse(p[3], out var units) ? new HandoverRequest(p[0], p[1], p[2], units) : null;

    public static HandoverResult? ReadResult(string? s) =>
        Split(s, 5, out var p) && int.TryParse(p[2], out var outcome) && Enum.IsDefined(typeof(Outcome), outcome)
        && int.TryParse(p[3], out var units) && int.TryParse(p[4], out var pay)
            ? new HandoverResult(p[0], p[1], (Outcome)outcome, units, pay) : null;

    private static bool Split(string? s, int count, out string[] parts)
    {
        parts = (s ?? "").Split('|');
        return parts.Length == count && parts[0].Length > 0;
    }
}
