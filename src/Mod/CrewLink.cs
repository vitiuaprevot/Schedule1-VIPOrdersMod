using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using VipOrders.Core;

namespace VipOrders;

/// <summary>Small shared values between players. The host owns the order and result; each player owns their request.</summary>
internal sealed class CrewLink : IDisposable
{
    private readonly string _version;
    private readonly SteamRoom _room = new("VipOrders_");
    private bool _announced;
    private ulong _lobby;
    private string _who = "";

    public CrewLink(string version) => _version = version;

    public bool InCrew => _room.Active;

    public void Tick()
    {
        if (!InCrew) { _announced = false; _who = ""; return; }
        if (_announced && _lobby == _room.Id) { TellWho(); SendResults(); return; }
        _announced = true; // also for another lobby, joined without leaving the last one first
        _lobby = _room.Id;
        Clear();
        _room.Write("Version", _version);
        MelonLogger.Msg($"In a co-op lobby.{(_room.IsHost ? " This is the host." : "")}");
        TellWho();
    }

    /// <summary>Writes down who else is here and which version they have, every time that changes.</summary>
    private void TellWho()
    {
        var versions = _room.Others.Select(id => _room.From(id, "Version")).Select(v => v == "" ? "without VIP Orders (or still loading)" : $"with VIP Orders {v}").ToList();
        var who = versions.Count == 0 ? "nobody else yet" : string.Join(", ", versions.Select(v => "1 player " + v));
        if (who == _who) return;
        _who = who;
        MelonLogger.Msg($"In the lobby: {who}. You have {_version}.");
    }

    public string Order { get => _room.Shared("Order"); set => _room.Share("Order", value); }
    public string Stakeout { get => _room.Shared("Stakeout"); set => _room.Share("Stakeout", value); }
    public string Rival { get => _room.Shared("Rival"); set => _room.Share("Rival", value); }
    public string Heist { get => _room.Shared("Heist"); set => _room.Share("Heist", value); }
    public string Hit { get => _room.Shared("Hit"); set => _room.Share("Hit", value); }
    public string Party { get => _room.Shared("Party"); set => _room.Share("Party", value); }

    // One for each seller, so two answers at once don't replace each other.
    private readonly Dictionary<string, string> _results = new();
    public string ResultFor(string seller) => _room.Shared("Result_" + seller);
    public void SendResult(HandoverResult result)
    {
        _results[result.Seller] = Wire.Write(result);
        SendResults();
    }

    // Again and again, in case Steam didn't take it. What's been sent already isn't sent twice.
    private void SendResults() { foreach (var (seller, text) in _results) _room.Share("Result_" + seller, text); }

    public string MyRequest { set => _room.Write("Request", value); }
    public string MyReply { set => _room.Write("Reply", value); }
    /// <summary>The fight with the hitman that this player has nearly lost.</summary>
    public string MyHurt { set => _room.Write("Hurt", value); }
    public string MyCallOut { set => _room.Write("CallOut", value); }

    public IEnumerable<string> Hurts => All("Hurt");
    public IEnumerable<string> CallOuts => All("CallOut");
    public IEnumerable<string> Requests => All("Request");
    public IEnumerable<string> Replies => All("Reply");

    private List<string> All(string key) => _room.Others.Select(id => _room.From(id, key)).Where(v => v != "").ToList();

    /// <summary>Null when everyone in the lobby has this version, otherwise what's wrong.</summary>
    public string? VersionProblem()
    {
        foreach (var id in _room.Others)
        {
            var theirs = _room.From(id, "Version");
            if (theirs != _version) return theirs == "" ? "The other player doesn't have VIP Orders." : $"The other player has VIP Orders {theirs}, you have {_version}.";
        }
        return null;
    }

    /// <summary>The lobby stays when a game ends, so what was said in the last one has to go.</summary>
    private void Clear()
    {
        Order = Stakeout = Party = Rival = Heist = Hit = MyRequest = MyReply = MyCallOut = "";
        foreach (var seller in _results.Keys) _room.Share("Result_" + seller, "");
        _results.Clear();
    }

    public void Dispose()
    {
        if (_announced) Clear();
        _announced = false;
    }
}
