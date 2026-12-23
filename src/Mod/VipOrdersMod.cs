using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppFishNet;
using Il2CppScheduleOne.Persistence;
using MelonLoader;
using S1API.GameTime;
using S1API.Map;
using UnityEngine;
using UnityEngine.InputSystem;
using VipOrders.Core;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

[assembly: MelonInfo(typeof(VipOrders.VipOrdersMod), "VIP Orders", VipOrders.VipOrdersMod.Version, "vitiuaprevot")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace VipOrders;

/// <summary>
/// The host's game makes the orders and decides every handover. The other player's game shows the order and asks.
/// Test keys for the host: F7 an easy order (Calming), Shift+F7 a real one, F8 a cop, F9 writes down where you're standing.
/// </summary>
public sealed class VipOrdersMod : MelonMod
{
    public const string Version = "0.2.4";
    private const float LeaveDistance = 30f;

    private readonly System.Random _rng = new();
    private readonly OrderBook _book;
    private readonly CrewLink _link = new(Version);
    private readonly HashSet<string> _answered = new();
    private Dictionary<string, string[]> _lastOrders = new();
    private SharedOrder? _order;
    private string? _waitingFor, _lastError, _lastProblem;
    private float _waitingUntil, _nextTick;
    private int _tryAgainAt;
    private bool _inGame, _ready;
    private readonly Meetup _meetup = new();
    private VipContact? _lastClient;

    public VipOrdersMod() => _book = new OrderBook(_rng);

    private static bool IsHost => InstanceFinder.IsServer;

    public override void OnInitializeMelon()
    {
        VipContact.HandoverChosen += c => Safely("hand over", () => AskToHandOver(c));
        VipContact.Accepted += c => Safely("accept", () => TapReply(c, true));
        VipContact.Passed += c => Safely("pass", () => TapReply(c, false));
    }

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        if (sceneName is not ("Main" or "Menu")) return;
        _inGame = sceneName == "Main";
        _ready = false;
        _book.Clear();
        _lastOrders = new();
        _order = null;
        StopWaiting();
        ClearReply();
        _meetup.Clear();
        _lastClient = null;
        _marked = null;
        _tryAgainAt = 0;
        _answered.Clear();
        if (_inGame) return;
        VipSave.Data = null;
        _link.Dispose();
    }

    public override void OnUpdate()
    {
        if (!_inGame || GamePlayer.Local == null) return;
        if (_ready && IsHost && Keyboard.current is { } keys)
        {
            if (keys.f7Key.wasPressedThisFrame) Safely("start an order", () => StartOrder(true, false, !keys.shiftKey.isPressed));
            if (keys.f8Key.wasPressedThisFrame) Safely("start a cop order", () => StartOrder(true, true));
            if (keys.f9Key.wasPressedThisFrame) LoggerInstance.Msg($"You're at {GamePlayer.Local.transform.position:F2}.");
        }
        if (Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + 0.5f;
        Safely("sync", Tick);
    }

    private void Tick()
    {
        if (!_ready)
        {
            if (LoadManager.Instance == null || !LoadManager.Instance.IsGameLoaded) return;
            if (IsHost) Restore();
            _ready = true;
        }
        _link.Tick();
        if (IsHost) HostTick();
        else GuestTick();
        if (_order is { Stage: Stage.Offered } offer) VipContact.Find(offer.Contact)?.ConnectReplies();
        ShowMarker();
    }

    private const string MarkerId = "vip_orders_meetup";
    private string? _marked;

    /// <summary>Marks the meetup on this player's map while the order is on.</summary>
    private void ShowMarker()
    {
        var open = _order is { Stage: Stage.Open } ? _order : null;
        var wanted = open == null ? null : $"{open.Id} {open.Spot}";
        if (_marked == wanted) return;
        MapPOIManager.Remove(MarkerId);
        _marked = wanted;
        if (open == null || GameFacts.Spot(open.Spot) is not { } spot) return;
        new MapPOIBuilder(MarkerId).WithLabel(Voices.Marker(open, GameFacts.NameOf)).WithPosition(spot.CustomerStandPoint.position).Build();
    }

    // Host

    private void Restore()
    {
        if (VipSave.Data is not { } saved) return;
        saved.ApplyTo(_book);
        _lastOrders = saved.LastOrders ?? new();
        LoggerInstance.Msg($"Loaded: level {_book.Progress.Level}, order {_book.Stage}, next order at minute {_book.NextOfferAt} (now {GameFacts.Now}).");
    }

    private void HostTick()
    {
        int now = GameFacts.Now;
        foreach (var text in _link.Requests)
            if (Wire.ReadRequest(text) is { } request && _answered.Add(request.RequestId)) _link.Result = Wire.Write(Answer(request));

        foreach (var text in _link.Replies)
            if (_answered.Add(text) && Wire.ReadReply(text) is { } reply)
                AnswerOffer(_book.Current is { } o ? VipContact.Find(o.Contact) : null, reply.OrderId, reply.Yes);

        var change = _book.PassTime(now);
        if (change != Change.None)
        {
            LoggerInstance.Msg($"Order {_book.Current!.Id}: {change}. Level {_book.Progress.Level}.");
            var contact = VipContact.Find(_book.Current.Contact);
            contact?.SendTextMessage(change == Change.Missed ? contact.Voice.Missed : "Never mind, I found someone else.");
        }
        if (_book.Stage is Stage.None or Stage.Done && _book.NextOfferAt > 0 && now >= _book.NextOfferAt && now >= _tryAgainAt && !TimeManager.SleepInProgress)
            StartOrder(false, false);
        MoveClient(now);
        Publish();
    }

    private void StartOrder(bool test, bool cop, bool easy = false)
    {
        if (_link.VersionProblem() is { } problem)
        {
            if (test || problem != _lastProblem) LoggerInstance.Warning(problem);
            _lastProblem = problem;
            return;
        }
        if (_book.Stage is Stage.Offered or Stage.Open) { LoggerInstance.Msg("There's already an order going."); return; }
        int now = GameFacts.Now;
        _tryAgainAt = now + OrderBook.Day;

        var kitchen = new GameFacts();
        var recipe = OrderMaker.Make(kitchen, Levels.Get(cop ? 1 : _book.Progress.Level), _rng);
        var spot = GameFacts.PickSpot(_rng, test ? GamePlayer.Local.transform.position : null);
        string? last = _book.Current?.Contact;
        var contact = VipContact.Find(cop ? Voices.Stranger.Id : Voices.Pick(_rng, last).Id);
        if (recipe == null || spot == null || contact == null)
        {
            LoggerInstance.Warning($"Can't make an order yet (mix: {recipe != null}, place: {spot != null}, client: {contact != null}).");
            return;
        }
        if (easy) recipe = OrderMaker.Easy(kitchen, "calming") ?? recipe;
        // A cop test order takes whatever the host is already carrying.
        if (cop && Inventory.AnyEffect() is { } carried) recipe = recipe with { Wanted = new[] { carried }, Banned = Array.Empty<string>() };

        var order = new Order(Guid.NewGuid().ToString("N")[..8], contact.Voice.Id, recipe.Wanted, recipe.Banned, recipe.Amount, recipe.Pay,
            recipe.Days, spot, cop, now, 0, test);
        if (!_book.Offer(order)) return;
        LoggerInstance.Msg($"Order {order.Id} from {contact.Voice.Name}: {order.Amount} x [{string.Join(", ", order.Wanted)}], not [{string.Join(", ", order.Banned)}], ${order.Pay}. "
            + $"One way: {recipe.Product} + {string.Join(" + ", recipe.Ingredients)}.");
        contact.TextOffer(Voices.Offer(order, kitchen.EffectName));
        Publish();
    }

    private void AnswerOffer(VipContact? contact, string orderId, bool yes)
    {
        var answer = _book.Reply(orderId, yes, GameFacts.Now);
        if (answer == Answered.Ignored) return;
        LoggerInstance.Msg($"Reply to order {orderId}: {answer}. Deadline: minute {_book.Current?.Deadline} (now {GameFacts.Now}).");
        if (answer == Answered.TooLate) { contact?.SendTextMessage("Too late, I'm sorted."); return; }
        if (answer == Answered.Accepted)
        {
            var order = _book.Current!;
            contact?.SendTextMessage(Voices.Details(order, GameFacts.Spot(order.Spot)?.GetDescription() ?? "the usual spot"));
            MoveClient(GameFacts.Now);
        }
        Publish();
    }

    /// <summary>Brings the client to the meetup during its hours, and sends them home once nobody's close enough to see it.</summary>
    private void MoveClient(int now)
    {
        // S1API puts its characters at their starting place a few seconds after loading, which would undo an earlier move.
        if (!S1API.Entities.NPC.CustomNpcsReady) return;
        var order = _book.Current;
        var due = order != null && _book.Stage == Stage.Open && OrderBook.MeetingNow(order, now) ? VipContact.Find(order.Contact) : null;
        var spot = due == null ? null : GameFacts.Spot(order!.Spot);
        if (spot == null) due = null;
        var stand = spot?.CustomerStandPoint;

        bool near = _lastClient != null && GamePlayer.PlayerList.ToArray().Any(p => p != null && Vector3.Distance(p.transform.position, _lastClient.Position) < LeaveDistance);
        var move = _meetup.Next(due?.Voice.Id, due == null ? null : order!.Spot, near, due == null ? 0 : Vector3.Distance(due.Position, stand!.position));
        if (move.SendHome != null && VipContact.Find(move.SendHome) is { } leaving) leaving.Movement.Warp(leaving.Home);
        if (due != null) _lastClient = due;
        if (!move.Bring) return;
        due!.Movement.Warp(stand!.position);
        due.Movement.FacePoint(stand.position + stand.forward * 2f);
        LoggerInstance.Msg($"{due.Voice.Name} is waiting at {stand.position:F1}: {spot!.GetDescription()}.");
    }

    /// <summary>Keeps the save and the other player up to date.</summary>
    private void Publish()
    {
        VipSave.Data = SaveData.From(_book, _lastOrders);
        _order = _book.Current is { } o ? SharedOrder.From(o, _book.Stage) : null;
        var text = _order == null ? "" : Wire.Write(_order);
        if (_link.InCrew && _link.Order != text) _link.Order = text;
    }

    private HandoverResult Answer(HandoverRequest request)
    {
        var result = _book.HandOver(request, GameFacts.Now, GameFacts.EffectsOf);
        LoggerInstance.Msg($"Handover: {result}. Level {_book.Progress.Level}.");
        if (result.Outcome == Outcome.Refused) return result;
        var order = _book.Current!;
        if (result.Outcome == Outcome.Paid && order.Contact != Voices.Stranger.Id) _lastOrders[order.Contact] = order.Wanted;
        if (result.Outcome == Outcome.Busted)
        {
            var seller = GamePlayer.PlayerList.ToArray().FirstOrDefault(p => p.PlayerCode == result.Seller);
            if (seller != null && VipContact.Find(order.Contact) is { } client) MelonCoroutines.Start(Sting.Spring(seller, client));
            else LoggerInstance.Warning("Couldn't find the seller to send police after.");
        }
        Publish();
        return result;
    }

    // The other player

    private void GuestTick()
    {
        _order = Wire.ReadOrder(_link.Order);
        if (_replyUntil > 0 && Time.unscaledTime > _replyUntil) ClearReply();
        if (_waitingFor == null) return;
        if (Wire.ReadResult(_link.Result) is { } result && result.RequestId == _waitingFor) Finish(result);
        else if (Time.unscaledTime > _waitingUntil)
        {
            LoggerInstance.Warning("The host didn't answer the handover. Nothing was taken.");
            StopWaiting();
            _talkingTo?.Say("Something's off. Try me again.");
        }
    }

    // Either player

    private float _replyUntil;

    private void TapReply(VipContact contact, bool yes)
    {
        var id = _order?.Contact == contact.Voice.Id ? _order.Id : "";
        if (IsHost) { AnswerOffer(contact, id, yes); return; }
        if (id == "") return;
        LoggerInstance.Msg($"Answering order {id}: {(yes ? "yes" : "no")}.");
        _link.MyReply = Wire.Write(new OfferReply(id, yes));
        _replyUntil = Time.unscaledTime + 10f;
    }

    // Like a request, a reply shouldn't be left lying around.
    private void ClearReply()
    {
        if (_replyUntil > 0) _link.MyReply = "";
        _replyUntil = 0;
    }

    // Whoever hands it over

    private VipContact? _talkingTo;
    private SharedOrder? _handing;

    private void AskToHandOver(VipContact contact)
    {
        if (_waitingFor != null) return;
        if (_order is not { Stage: Stage.Open } order || order.Contact != contact.Voice.Id)
        {
            LoggerInstance.Msg($"{contact.Voice.Name} isn't waiting on anything. Order: {_order?.Stage} from {_order?.Contact}.");
            contact.Say("I'm not waiting on anything.");
            return;
        }
        if (Inventory.Pick(order) is not { } products)
        {
            var why = Inventory.WhyNot(order);
            LoggerInstance.Msg($"{contact.Voice.Name} won't take it: {why} Carrying: {Inventory.Describe()}");
            contact.Say(why);
            return;
        }
        _talkingTo = contact;
        _handing = order;
        var request = new HandoverRequest(Guid.NewGuid().ToString("N")[..8], order.Id, GamePlayer.Local.PlayerCode, order.Amount, products);
        if (IsHost) { Finish(Answer(request)); return; }
        if (!_link.InCrew) { contact.Say("Something's off. Try me again."); return; }
        _waitingFor = request.RequestId;
        _waitingUntil = Time.unscaledTime + 10f;
        _link.MyRequest = Wire.Write(request);
    }

    private void Finish(HandoverResult result)
    {
        StopWaiting();
        LoggerInstance.Msg($"Result for me: {result}");
        if (result.Outcome == Outcome.Refused) { _talkingTo?.Say("Not now."); return; }
        if (!Inventory.Take(_handing!))
        {
            LoggerInstance.Warning("The product was gone before the handover finished.");
            _talkingTo?.Say("Where did it go? Deal's off.");
            return;
        }
        if (result.Outcome == Outcome.Paid)
        {
            Inventory.Pay(result.Pay);
            _talkingTo?.Say(_talkingTo.Voice.Paid);
            return;
        }
        _talkingTo?.Say("Police! Don't move!");
        Sting.MakeWanted(GamePlayer.Local);
    }

    // A request left lying around could be answered later, when nobody's at the client any more.
    private void StopWaiting()
    {
        if (_waitingFor != null) _link.MyRequest = "";
        _waitingFor = null;
    }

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
