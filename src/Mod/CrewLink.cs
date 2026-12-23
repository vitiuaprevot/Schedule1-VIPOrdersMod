using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;

namespace VipOrders;

/// <summary>Small shared values between players. The host owns the order and result; each player owns their request.</summary>
internal sealed class CrewLink : IDisposable
{
    private readonly string _version;
    private readonly SteamRoom _room = new("VipOrders_");
    private bool _announced;

    public CrewLink(string version) => _version = version;

    public bool InCrew => _room.Active;

    public void Tick()
    {
        if (!InCrew) { _announced = false; return; }
        if (_announced) return;
        _announced = true;
        Clear();
        _room.Write("Version", _version);
        MelonLogger.Msg($"In a co-op lobby with {_room.Others.Count} other player(s). {(_room.IsHost ? "This is the host." : "")}");
    }

    public string Order { get => _room.Shared("Order"); set => _room.Share("Order", value); }
    public string Result { get => _room.Shared("Result"); set => _room.Share("Result", value); }
    public string Stakeout { get => _room.Shared("Stakeout"); set => _room.Share("Stakeout", value); }
    public string Party { get => _room.Shared("Party"); set => _room.Share("Party", value); }
    public string MyRequest { set => _room.Write("Request", value); }
    public string MyReply { set => _room.Write("Reply", value); }
    public string MyCallOut { set => _room.Write("CallOut", value); }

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
    private void Clear() => Order = Result = Stakeout = Party = MyRequest = MyReply = MyCallOut = "";

    public void Dispose()
    {
        if (_announced) Clear();
        _announced = false;
    }
}
