using System;
using System.Collections.Generic;

namespace VipOrders.Core;

/// <summary>Some packaged product.</summary>
public sealed record Parcel(string Product, string Packaging, int Quality, int Count);

/// <summary>What's kept with the host's save.</summary>
public sealed class SaveData
{
    public int Format { get; set; } = 1;
    public Order? Order { get; set; }
    public Stage Stage { get; set; }
    public int Level { get; set; } = 1;
    public int Finished { get; set; }
    public int NextOfferAt { get; set; }

    public int Orders { get; set; }
    public bool LastBad { get; set; }
    public int Watched { get; set; }

    /// <summary>The effects each regular last bought.</summary>
    public Dictionary<string, string[]> LastOrders { get; set; } = new();

    /// <summary>How many good deals each regular has had, see <see cref="Core.Trust"/>.</summary>
    public Dictionary<string, int> Trust { get; set; } = new();

    /// <summary>What a robber took and the host hasn't got back yet.</summary>
    public Parcel[] Owed { get; set; } = Array.Empty<Parcel>();

    public RatState? Rat { get; set; }
    public PartyState? Party { get; set; }
    public RivalState? Rival { get; set; }
    public HeistState? Heist { get; set; }
    public HitState? Hit { get; set; }

    public static SaveData From(OrderBook book, Dictionary<string, string[]> lastOrders, Trust? trust = null, Rat? rat = null, Party? party = null, Parcel[]? owed = null, Rival? rival = null, Heist? heist = null, Hit? hit = null) => new()
    {
        Order = book.Current,
        Stage = book.Stage,
        Level = book.Progress.Level,
        Finished = book.Progress.Finished,
        NextOfferAt = book.NextOfferAt,
        Orders = book.History.Orders,
        LastBad = book.History.LastBad,
        Watched = book.History.Watched,
        LastOrders = new Dictionary<string, string[]>(lastOrders),
        Trust = trust?.Deals ?? new(),
        Owed = owed ?? Array.Empty<Parcel>(),
        Rat = rat?.Saved,
        Party = party?.State,
        Rival = rival?.Saved,
        Heist = heist?.Saved,
        Hit = hit?.Saved
    };

    public void ApplyTo(OrderBook book)
    {
        bool usable = Order is { Id: not null, Contact: not null, Wanted: not null, Banned: not null, Spot: not null }
            && Enum.IsDefined(typeof(Kind), Order.Kind)
            && Order.Partner is null or { Contact: not null, Spot: not null, Kind: Kind.Real or Kind.Sting or Kind.Setup }
            && Enum.IsDefined(typeof(Stage), Stage) && Stage != Stage.None;
        book.Restore(usable ? Order : null, usable ? Stage : Stage.None,
            new Progress(Levels.Get(Level).Number, Math.Clamp(Finished, 0, 1)), Math.Max(0, NextOfferAt), new History(Math.Max(0, Orders), LastBad, Math.Clamp(Watched, 0, 3)));
    }
}
