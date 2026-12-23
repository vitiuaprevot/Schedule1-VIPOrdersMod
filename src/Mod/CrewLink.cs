using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using SteamNetworkLib;
using SteamNetworkLib.Sync;

namespace VipOrders;

/// <summary>Small shared values between players. The host owns the order and result; each player owns their request.</summary>
internal sealed class CrewLink : IDisposable
{
    private readonly string _version;
    private SteamNetworkClient? _client;
    private HostSyncVar<string>? _order, _result;
    private ClientSyncVar<string>? _request, _reply, _callOut, _versions;
    private bool _announced;

    public CrewLink(string version) => _version = version;

    public bool InCrew => _client is { IsInitialized: true, IsInLobby: true };

    public void Tick()
    {
        if (_client == null)
        {
            var client = new SteamNetworkClient();
            if (!client.TryInitialize()) { client.Dispose(); return; }
            var options = new NetworkSyncOptions { KeyPrefix = "VipOrders_" };
            _order = client.CreateHostSyncVar("Order", "", options);
            _result = client.CreateHostSyncVar("Result", "", options);
            _request = client.CreateClientSyncVar("Request", "", options);
            _reply = client.CreateClientSyncVar("Reply", "", options);
            _callOut = client.CreateClientSyncVar("CallOut", "", options);
            _versions = client.CreateClientSyncVar("Version", "", options);
            _client = client;
        }
        if (!InCrew) { _announced = false; return; }
        if (!_announced)
        {
            _versions!.Value = _version;
            _announced = true;
            MelonLogger.Msg($"In a co-op lobby with {_client.GetRemoteMembers().Count} other player(s). Lobby host: {_client.IsHost}.");
        }
        _order!.Refresh();
        _result!.Refresh();
        _request!.Refresh();
        _reply!.Refresh();
        _callOut!.Refresh();
        _versions!.Refresh();
    }

    public string Order { get => InCrew ? _order!.Value ?? "" : ""; set { if (InCrew) _order!.Value = value; } }
    public string Result { get => InCrew ? _result!.Value ?? "" : ""; set { if (InCrew) _result!.Value = value; } }
    public string MyRequest { set { if (InCrew) _request!.Value = value; } }

    public string MyReply { set { if (InCrew) _reply!.Value = value; } }

    public string MyCallOut { set { if (InCrew) _callOut!.Value = value; } }

    public IEnumerable<string> CallOuts => All(_callOut);
    public IEnumerable<string> Requests => All(_request);
    public IEnumerable<string> Replies => All(_reply);

    private IEnumerable<string> All(ClientSyncVar<string>? values) =>
        InCrew ? values!.GetAllValues().Values.Where(v => !string.IsNullOrEmpty(v)).ToList() : Enumerable.Empty<string>();

    /// <summary>Null when everyone in the lobby has this version, otherwise what's wrong.</summary>
    public string? VersionProblem()
    {
        if (!InCrew) return null;
        foreach (var member in _client!.GetRemoteMembers())
        {
            var theirs = _versions!.GetValue(member.SteamId);
            if (theirs != _version) return string.IsNullOrEmpty(theirs) ? "The other player doesn't have VIP Orders." : $"The other player has VIP Orders {theirs}, you have {_version}.";
        }
        return null;
    }

    public void Dispose()
    {
        _client?.Dispose();
        _client = null;
        _announced = false;
    }
}
