using System;
using System.Linq;
using Il2CppFishNet;
using MelonLoader;
using S1API.Law;
using UnityEngine;
using UnityEngine.InputSystem;
using VipOrders.Core;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;
using ModPlayer = S1API.Entities.Player;

[assembly: MelonInfo(typeof(VipOrders.VipOrdersMod), "VIP Orders", VipOrders.VipOrdersMod.Version, "vitiuaprevot")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace VipOrders;

/// <summary>0.1: a co-op test. The host presses F7 for a real client or F8 for a cop.</summary>
public sealed class VipOrdersMod : MelonMod
{
    public const string Version = "0.1.1";
    private const int TestAmount = 5, TestPay = 500;

    private readonly OrderBook _book = new();
    private readonly CrewLink _link = new(Version);
    private SharedOrder? _order;
    private string? _waitingFor;
    private float _waitingUntil, _nextTick;
    private bool _inGame;

    private static bool IsHost => InstanceFinder.IsServer;
    private static VipClient? Client => S1API.Entities.NPC.Get<VipClient>() as VipClient;

    public override void OnInitializeMelon() => VipClient.HandoverChosen += AskToHandOver;

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        if (sceneName is not ("Main" or "Menu")) return;
        _inGame = sceneName == "Main";
        _book.Clear();
        _order = null;
        _waitingFor = null;
        if (!_inGame) _link.Dispose();
    }

    public override void OnUpdate()
    {
        if (!_inGame || GamePlayer.Local == null) return;
        if (IsHost && Keyboard.current is { } keys)
        {
            if (keys.f7Key.wasPressedThisFrame) Safely("start an order", () => StartOrder(false));
            if (keys.f8Key.wasPressedThisFrame) Safely("start a cop order", () => StartOrder(true));
        }
        if (Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + 0.5f;
        Safely("sync", Tick);
    }

    private void Tick()
    {
        _link.Tick();
        if (IsHost)
        {
            foreach (var text in _link.Requests)
                if (Wire.ReadRequest(text) is { } request) Answer(request);
            return;
        }
        var order = Wire.ReadOrder(_link.Order);
        if (order != null && order != _order) { _order = order; LoggerInstance.Msg($"Order from the host: {order}"); }
        if (_waitingFor == null) return;
        if (Wire.ReadResult(_link.Result) is { } result && result.RequestId == _waitingFor) Finish(result);
        else if (Time.unscaledTime > _waitingUntil)
        {
            LoggerInstance.Warning("The host didn't answer the handover. Nothing was taken.");
            _waitingFor = null;
            Client?.Say("Something's off. Try me again.");
        }
    }

    // Host

    private void StartOrder(bool cop)
    {
        var client = Client;
        if (client == null) { LoggerInstance.Warning("The client hasn't spawned."); return; }
        if (_link.VersionProblem() is { } problem) { LoggerInstance.Warning(problem); return; }
        var order = new Order(Guid.NewGuid().ToString("N")[..8], TestAmount, TestPay, cop);
        if (!_book.Offer(order)) { LoggerInstance.Msg("There's already an order going."); return; }
        LoggerInstance.Msg($"Order {order.Id} offered.");
        Share();
        client.TextOffer(order.Amount, order.Pay, () => Safely("accept", () => Accept(order)), () => Safely("pass", () => Pass(order)));
    }

    private void Accept(Order order)
    {
        if (!_book.Accept(order.Id)) return;
        LoggerInstance.Msg($"Order {order.Id} accepted.");
        Share();
        var me = GamePlayer.Local.transform;
        var spot = me.position + me.forward * 3f;
        var client = Client!;
        client.Movement.Warp(spot);
        client.Movement.FacePoint(me.position);
        client.SendTextMessage("I'm right outside. Come find me.");
        LoggerInstance.Msg($"Client moved to {client.Position}.");
    }

    private void Pass(Order order)
    {
        if (!_book.Pass(order.Id)) return;
        LoggerInstance.Msg($"Order {order.Id} passed.");
        Share();
    }

    private void Share()
    {
        var o = _book.Current;
        if (o == null) return;
        _order = new SharedOrder(o.Id, _book.Stage, o.Amount, o.Pay);
        _link.Order = Wire.Write(_order);
    }

    private HandoverResult Answer(HandoverRequest request)
    {
        var before = _book.Stage;
        var result = _book.HandOver(request);
        if (_link.Result != Wire.Write(result) && request.Seller != GamePlayer.Local.PlayerCode && NewAnswer(result.RequestId))
            _link.Result = Wire.Write(result);
        if (before == _book.Stage) return result;
        LoggerInstance.Msg($"Handover: {result}");
        Share();
        if (result.Outcome == Outcome.Busted)
        {
            var seller = ModPlayer.All.FirstOrDefault(p => CodeOf(p) == result.Seller);
            LoggerInstance.Msg(seller == null ? "Couldn't find the seller to send police after." : "Police called on the seller.");
            if (seller != null) LawManager.CallPolice(seller);
        }
        return result;
    }

    private readonly System.Collections.Generic.HashSet<string> _sent = new();
    private bool NewAnswer(string requestId) => _sent.Add(requestId);

    private static string? CodeOf(ModPlayer player) =>
        GamePlayer.PlayerList.ToArray().FirstOrDefault(p => p.transform == player.Transform)?.PlayerCode;

    // Whoever hands it over

    private void AskToHandOver() => Safely("hand over", () =>
    {
        if (_waitingFor != null) return;
        if (_order is not { Stage: Stage.Open } order) { Client?.Say("I'm not waiting on anything."); return; }
        if (!Inventory.Has(order.Amount)) { Client?.Say($"I need exactly {order.Amount} units, packaged."); return; }
        var request = new HandoverRequest(Guid.NewGuid().ToString("N")[..8], order.Id, GamePlayer.Local.PlayerCode, order.Amount);
        if (IsHost) { Finish(Answer(request)); return; }
        _waitingFor = request.RequestId;
        _waitingUntil = Time.unscaledTime + 10f;
        _link.MyRequest = Wire.Write(request);
        LoggerInstance.Msg($"Asked the host: {request}");
    });

    private void Finish(HandoverResult result)
    {
        _waitingFor = null;
        LoggerInstance.Msg($"Result for me: {result}");
        if (result.Outcome == Outcome.Refused) { Client?.Say("Too late, I'm sorted."); return; }
        if (!Inventory.Take(result.Units)) { LoggerInstance.Warning("The product was gone before the handover finished."); return; }
        if (result.Outcome == Outcome.Paid)
        {
            Inventory.Pay(result.Pay);
            Client?.Say("Pleasure doing business.");
            return;
        }
        Client?.Say("Police! Don't move!");
        ModPlayer.Local.CrimeData.SetPursuitLevel(PursuitLevel.Arresting);
    }

    private string? _lastError;

    private void Safely(string what, Action action)
    {
        try { action(); }
        catch (Exception e)
        {
            var error = $"{what}: {e.GetType()} {e.Message}";
            if (error == _lastError) return; // syncing runs twice a second, so don't repeat the same error
            _lastError = error;
            LoggerInstance.Error($"Couldn't {what}: {e}");
        }
    }
}
