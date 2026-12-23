using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppFishNet;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.UI;
using Il2CppScheduleOne.UI.Phone.Messages;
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
/// Test keys for the host, if they're on in the settings: F6 takes you to the client or, in a fight, to the robber, Shift+F6 knocks the robber out, F7 an easy order (Calming), Shift+F7 a real one, F8 a cop, Shift+F8 a cop who changes the place, F10 a robber, Shift+F10 someone following you, F9 writes down where you're standing.
/// </summary>
public sealed class VipOrdersMod : MelonMod
{
    public const string Version = "0.9.2";
    private const float LeaveDistance = 30f, MoveDistance = 45f;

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
        Settings.Load();
        VipContact.HandoverChosen += c => Safely("hand over", () => AskToHandOver(c));
        VipContact.Replied += (c, word) => Safely("reply", () => TapReply(c, word));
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
        _hidFor = null;
        Lookouts.Forget();
        Robber.Forget();
        Inventory.Forget();
        CallOuts.Forget();
        _callOutUntil = _nextCallOut = 0;
        _nudges = new();
        _levels = new();
        _pause = new();
        VipTail.Forget();
        _robbedOf = _robbery = null;
        _gettingBack = _toldNoRoom = false;
        _tryAgainAt = 0;
        _answered.Clear();
        if (_inGame) return;
        VipSave.Data = null;
        _link.Dispose();
    }

    public override void OnUpdate()
    {
        if (!_inGame || GamePlayer.Local == null) return;
        if (Settings.TestKeys && _ready && IsHost && Keyboard.current is { } keys)
        {
            if (keys.f6Key.wasPressedThisFrame && keys.shiftKey.isPressed) Safely("knock the robber out", () => LoggerInstance.Msg(Robber.KnockOut() ? "Knocked the robber out." : "There's no robber."));
            else if (keys.f6Key.wasPressedThisFrame) Safely("go to the client", GoToClient);
            if (keys.f7Key.wasPressedThisFrame) Safely("start an order", () => StartOrder(keys.shiftKey.isPressed ? Test.Real : Test.Easy));
            if (keys.f8Key.wasPressedThisFrame) Safely("start a cop order", () => StartOrder(keys.shiftKey.isPressed ? Test.MovingSting : Test.Sting));
            if (keys.f10Key.wasPressedThisFrame && keys.shiftKey.isPressed) Safely("start a tail", () => { Hideouts.Tell = true; VipTail.Follow(GamePlayer.Local, Voices.Stranger.Id); });
            else if (keys.f10Key.wasPressedThisFrame) Safely("start a robbery", () => StartOrder(Test.Setup));
            if (keys.f9Key.wasPressedThisFrame) LoggerInstance.Msg($"You're at {GamePlayer.Local.transform.position:F2}.");
        }
        if (_ready && CallOuts.Pressed && Time.unscaledTime >= _nextCallOut) Safely("call someone out", CallOut);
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
            _checkButtonsAt = Time.unscaledTime + 10f;
        }
        _link.Tick();
        if (_pause.Tick(_link.VersionProblem(), Time.unscaledTime))
        {
            LoggerInstance.Warning($"Orders are paused. {_link.VersionProblem()}");
            Notify(Popups.Paused);
        }
        if (IsHost) HostTick();
        else GuestTick();
        if (_order is { Stage: Stage.Offered or Stage.Open } order) VipContact.Find(order.Contact)?.ConnectReplies();
        ShowMarker();
        ReadCallOuts();
        if (_gettingBack) GetBack();
        if (_levels.Next(_order) is { } level)
            Notify(Popups.Level(level.From, level.To));
        if (Settings.Reminders) Remind();
    }

    private Nudges _nudges = new();
    private LevelNews _levels = new();
    private Pause _pause = new();

    private void Remind()
    {
        var nudge = _nudges.Next(_order, GameFacts.Now, () => Inventory.Pick(_order!) != null);
        if (nudge == Nudge.None) return;
        var name = Voices.Get(_order!.Contact).Name;
        Notify(nudge == Nudge.Carrying ? Popups.Carrying(name) : Popups.LastDay(name));
    }

    private const string MarkerId = "vip_orders_meetup";
    private string? _marked;

    /// <summary>Marks the meetup on this player's map while the order is on.</summary>
    private void ShowMarker()
    {
        var open = Settings.Marker && _order is { Stage: Stage.Open } ? _order : null;
        var wanted = open == null ? null : $"{open.Id} {open.Spot}";
        if (_marked == wanted) return;
        MapPOIManager.Remove(MarkerId);
        _marked = wanted;
        if (open == null || GameFacts.Spot(open.Spot) is not { } spot) return;
        new MapPOIBuilder(MarkerId).WithLabel(Voices.Marker(open, GameFacts.NameOf)).WithPosition(spot.CustomerStandPoint.position).Build();
    }

    private float _callOutUntil, _nextCallOut;

    private void CallOut()
    {
        _nextCallOut = Time.unscaledTime + 1f;
        if (CallOuts.Point() is not { } call) { Notify(Popups.NobodyThere); return; }
        ShowCallOut(call);
        _link.MyCallOut = Wire.Write(call);
        _callOutUntil = Time.unscaledTime + 10f;
    }

    private void ReadCallOuts()
    {
        foreach (var text in _link.CallOuts)
            if (Wire.ReadCallOut(text) is { } call) ShowCallOut(call);
        CallOuts.Tick();
        // Not left lying around, or it would come up again for someone who joins later.
        if (_callOutUntil == 0 || Time.unscaledTime < _callOutUntil) return;
        _link.MyCallOut = "";
        _callOutUntil = 0;
    }

    private void ShowCallOut(CallOut call)
    {
        var client = _order is { Stage: Stage.Open } order ? GameFacts.Spot(order.Spot)?.CustomerStandPoint.position : null;
        if (CallOuts.Show(call, client) is not { } popup) return;
        Notify(popup);
        LoggerInstance.Msg($"{Popups.CalledOutBy(call)}: {popup.Text}.");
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
        RestoreButtons();
        foreach (var text in _link.Requests)
            if (Wire.ReadRequest(text) is { } request && _answered.Add(request.RequestId)) _link.Result = Wire.Write(Answer(request));

        foreach (var text in _link.Replies)
            if (_answered.Add(text) && Wire.ReadReply(text) is { } reply)
                AnswerText(_book.Current is { } o ? VipContact.Find(o.Contact) : null, reply.OrderId, reply.Word);

        if (_pause.On) _book.HoldDeadline(now);
        var change = _book.PassTime(now);
        if (change != Change.None)
        {
            LoggerInstance.Msg($"Order {_book.Current!.Id}: {change}. Level {_book.Progress.Level}.");
            var contact = VipContact.Find(_book.Current.Contact);
            contact?.TextEnd(change == Change.Missed ? Voices.Missed(_book.Current) : "Never mind, I found someone else.");
        }
        if (_book.Stage is Stage.None or Stage.Done && _book.NextOfferAt > 0 && now >= _book.NextOfferAt && now >= _tryAgainAt && !TimeManager.SleepInProgress)
            StartOrder(Test.No);
        MaybeMove(now);
        MoveClient(now);
        AfterDeals();
        Publish();
    }

    private void GoToClient()
    {
        if (Robber.Body is { } robber)
        {
            PlayerMovement.Instance.Teleport(robber.position + robber.forward * 2f, Quaternion.LookRotation(-robber.forward), true);
            return;
        }
        if (_order is not { Stage: Stage.Open } order || GameFacts.Spot(order.Spot) is not { } spot) { LoggerInstance.Msg("Nobody's waiting on you."); return; }
        var stand = spot.CustomerStandPoint;
        PlayerMovement.Instance.Teleport(stand.position + stand.forward * 2f, Quaternion.LookRotation(-stand.forward), true);
    }

    private enum Test { No, Easy, Real, Sting, MovingSting, Setup }

    private void StartOrder(Test test)
    {
        bool testing = test != Test.No, trap = test is Test.Sting or Test.MovingSting or Test.Setup;
        if (_link.VersionProblem() is { } problem)
        {
            if (testing || problem != _lastProblem) LoggerInstance.Warning(problem);
            _lastProblem = problem;
            return;
        }
        if (_book.Stage is Stage.Offered or Stage.Open) { LoggerInstance.Msg("There's already an order going."); return; }
        if (Robber.Fighting) { if (testing) LoggerInstance.Msg("Deal with the robber first."); return; }
        int now = GameFacts.Now;
        _tryAgainAt = now + OrderBook.Day;

        var kitchen = new GameFacts();
        var recipe = OrderMaker.Make(kitchen, Levels.Get(trap ? 1 : _book.Progress.Level), _rng);
        var spot = GameFacts.PickSpot(_rng, testing ? GamePlayer.Local.transform.position : null);
        var contact = VipContact.Find(trap ? Voices.Stranger.Id : Voices.Pick(_rng, _book.Current?.Contact).Id);
        if (recipe == null || spot == null || contact == null)
        {
            LoggerInstance.Warning($"Can't make an order yet (mix: {recipe != null}, place: {spot != null}, client: {contact != null}).");
            return;
        }
        if (test == Test.Easy) recipe = OrderMaker.Easy(kitchen, "calming") ?? recipe;
        // A trap takes whatever the host is already carrying.
        if (trap && Inventory.AnyEffect() is { } carried) recipe = recipe with { Wanted = new[] { carried }, Banned = Array.Empty<string>() };

        var id = contact.Voice.Id;
        bool regular = id != Voices.Stranger.Id;
        var kind = test == Test.Setup ? Kind.Setup : trap ? Kind.Sting : testing ? Kind.Real : Clients.Roll(_rng, _book.History, !regular || _lastOrders.ContainsKey(id));
        bool moves = test == Test.MovingSting || test is Test.No or Test.Real && Clients.Moves(_rng);
        var order = new Order(Guid.NewGuid().ToString("N")[..8], id, recipe.Wanted, recipe.Banned, recipe.Amount, recipe.Pay,
            recipe.Days, spot, kind, now, 0, testing, Clients.SoundsOff(_rng, kind, regular), moves ? GameFacts.PickNext(_rng, spot) : null);
        if (!_book.Offer(order)) return;
        LoggerInstance.Msg($"Order {order.Id} from {contact.Voice.Name}: {order.Amount} x [{string.Join(", ", order.Wanted)}], not [{string.Join(", ", order.Banned)}], ${order.Pay}. "
            + $"One way: {recipe.Product} + {string.Join(" + ", recipe.Ingredients)}.");
        contact.TextOffer(Voices.Offer(order, kitchen.EffectName, _rng), Questions.Ask(_lastOrders.ContainsKey(id)), StillAt(order.Id, Stage.Offered));
        Publish();
    }

    private Func<bool> StillAt(string orderId, Stage stage) => () => _book.Current?.Id == orderId && _book.Stage == stage;

    private static string PlaceName(string spot) => GameFacts.Spot(spot)?.GetDescription() ?? "the usual spot";

    private void AnswerText(VipContact? contact, string orderId, Word word)
    {
        var answer = _book.Reply(orderId, word, GameFacts.Now);
        if (answer == Answered.Ignored) return;
        LoggerInstance.Msg($"Reply to order {orderId}: {answer}. Deadline: minute {_book.Current?.Deadline} (now {GameFacts.Now}).");
        var order = _book.Current;
        switch (answer)
        {
            case Answered.TooLate:
                contact?.TextOnly("Too late, I'm sorted.");
                return;
            case Answered.Asked:
                var last = _lastOrders.TryGetValue(order!.Contact, out var bought) ? bought : null;
                contact?.TextOffer(Questions.Answer(Voices.Get(order.Contact), order.Kind, last, GameFacts.Customers(), GameFacts.Effects(), GameFacts.NameOf, _rng), null, StillAt(order.Id, Stage.Offered));
                break;
            case Answered.Accepted:
                contact?.TextOpen(Voices.Details(order!, PlaceName(order!.Spot)), StillAt(order.Id, Stage.Open));
                MoveClient(GameFacts.Now);
                break;
            case Answered.Passed:
                contact?.TextEnd(null);
                break;
            case Answered.CalledOff:
                contact?.TextEnd(Voices.CalledOff(order!));
                break;
        }
        Publish();
    }

    /// <summary>Some clients change the place, once, when a player first gets close.</summary>
    private void MaybeMove(int now)
    {
        if (_book.Current is not { MovesTo: not null } order || _book.Stage != Stage.Open || !OrderBook.MeetingNow(order, now)) return;
        if (GameFacts.Spot(order.Spot) is { } spot && !AnyoneWithin(MoveDistance, spot.CustomerStandPoint.position)) return;
        if (!_book.MoveSpot()) return;
        LoggerInstance.Msg($"Order {order.Id}: the meetup moved.");
        VipContact.Find(order.Contact)?.TextOpen(Voices.NewPlace(order.Contact, PlaceName(_book.Current!.Spot)), StillAt(order.Id, Stage.Open));
    }

    internal static bool AnyoneWithin(float metres, Vector3 point) =>
        GamePlayer.PlayerList.ToArray().Any(p => p != null && Vector3.Distance(p.transform.position, point) < metres);

    private string? _hidFor;

    /// <summary>Officers or a robber hide while a bad client waits, and leave when the client does.</summary>
    private void MoveLookouts(int now, VipContact? client, Vector3 stand)
    {
        var order = _book.Current;
        var wanted = client != null && order!.Kind != Kind.Real ? $"{order.Id} {now / OrderBook.Day}" : null;
        if (wanted != null && wanted == _hidFor)
        {
            if (order!.Kind == Kind.Sting) Lookouts.Hold(stand);
            else if (!Robber.Hold(stand) && _book.GiveUp(now))
            {
                LoggerInstance.Msg("The robber was knocked out before the handover, so the client left.");
                client!.TextEnd("You found my friend. Forget it, we're gone.");
            }
            return;
        }
        if (wanted == null)
        {
            if (_hidFor != null) Lookouts.Release();
            if (_hidFor != null && !Robber.Fighting) Robber.Leave();
            _hidFor = null;
            return;
        }
        Hideouts.Tell = order!.AnyTime;
        bool hidden = false;
        Safely("hide anyone", () => hidden = order.Kind == Kind.Sting ? Lookouts.Hide(client!, stand, _rng) > 0 : Robber.Hide(client!, stand, _rng));
        if (hidden) { _hidFor = wanted; return; }
        // There must always be something to find, so without it the client is real.
        Lookouts.Release();
        Robber.Leave();
        Hideouts.Log("Nobody could hide, so this client is real.");
        _book.TurnReal();
    }

    /// <summary>Brings the client to the meetup during its hours, and sends them home once nobody's close enough to see it.</summary>
    private void MoveClient(int now)
    {
        // S1API puts its characters at their starting place a few seconds after loading, which would undo an earlier move.
        if (!S1API.Entities.NPC.CustomNpcsReady) return;
        var order = _book.Current;
        var due = order != null && _book.Stage == Stage.Open && order.MovesTo == null && OrderBook.MeetingNow(order, now) ? VipContact.Find(order.Contact) : null;
        var spot = due == null ? null : GameFacts.Spot(order!.Spot);
        if (spot == null) due = null;
        var stand = spot?.CustomerStandPoint;

        bool near = _lastClient != null && AnyoneWithin(LeaveDistance, _lastClient.Position);
        var move = _meetup.Next(due?.Voice.Id, due == null ? null : order!.Spot, near, due == null ? 0 : Vector3.Distance(due.Position, stand!.position));
        if (move.SendHome != null && VipContact.Find(move.SendHome) is { } leaving) leaving.Movement.Warp(leaving.Home);
        if (due != null) _lastClient = due;
        // Officers come once the client is standing there, because their places are measured from the client.
        if (!move.Bring) { MoveLookouts(now, due, due == null ? default : stand!.position); return; }
        Hideouts.Wake(due!.gameObject.GetComponent<Il2CppScheduleOne.NPCs.NPC>());
        due.Movement.Warp(stand!.position);
        due.Movement.FacePoint(stand.position + stand.forward * 2f);
        LoggerInstance.Msg($"{due.Voice.Name} is waiting at {stand.position:F1}: {spot!.GetDescription()}.");
    }

    /// <summary>Keeps the save and the other player up to date.</summary>
    private void Publish()
    {
        VipSave.Data = SaveData.From(_book, _lastOrders);
        _order = _book.Current is { } o ? SharedOrder.From(o, _book.Stage, _book.Progress.Level) : null;
        var text = _order == null ? "" : Wire.Write(_order);
        if (_link.InCrew && _link.Order != text) _link.Order = text;
    }

    private HandoverResult Answer(HandoverRequest request)
    {
        if (_pause.On || !AtMeetup())
        {
            LoggerInstance.Msg("Handover refused: orders are paused, or the client isn't ready at the meetup.");
            return new HandoverResult(request.RequestId, request.Seller, Outcome.Refused, 0, 0);
        }
        var result = _book.HandOver(request, GameFacts.Now, GameFacts.EffectsOf);
        LoggerInstance.Msg($"Handover: {result}. Level {_book.Progress.Level}.");
        if (result.Outcome == Outcome.Refused) return result;
        var order = _book.Current!;
        VipContact.Find(order.Contact)?.TextEnd(null);
        if (result.Outcome == Outcome.Paid && !order.AnyTime && order.Contact != Voices.Stranger.Id) _lastOrders[order.Contact] = order.Wanted;
        var seller = GamePlayer.PlayerList.ToArray().FirstOrDefault(p => p != null && p.PlayerCode == result.Seller);
        if (result.Outcome == Outcome.Paid && seller != null && !order.AnyTime && Clients.GetsTail(_rng))
        {
            Hideouts.Tell = false;
            VipTail.Follow(seller, order.Contact);
        }
        if (result.Outcome == Outcome.Robbed && seller != null)
        {
            _robbery = result.RequestId;
            Robber.Attack(seller);
        }
        if (result.Outcome == Outcome.Busted)
        {
            if (seller != null && VipContact.Find(order.Contact) is { } client) Lookouts.Spring(seller, client.Position);
            else LoggerInstance.Warning("Couldn't find the seller to send police after.");
        }
        Publish();
        return result;
    }

    // Someone could walk up to the client at home, or before anyone's hidden. A trap with nobody to find doesn't count.
    private bool AtMeetup() => _book.Stage != Stage.Open || (_book.Current is { } order && GameFacts.Spot(order.Spot) is { } spot
        && (order.Kind == Kind.Real || _hidFor != null) && VipContact.Find(order.Contact) is { } client && Vector3.Distance(client.Position, spot.CustomerStandPoint.position) < 10f);

    private float _checkButtonsAt;

    /// <summary>Once after loading: an order saved just before its text went out would have nothing to tap.</summary>
    private void RestoreButtons()
    {
        if (_checkButtonsAt == 0 || Time.unscaledTime < _checkButtonsAt || !S1API.Entities.NPC.CustomNpcsReady) return;
        _checkButtonsAt = 0;
        if (_book.Current is not { } order || VipContact.Find(order.Contact) is not { HasButtons: false, SentButtons: false } contact) return;
        if (_book.Stage == Stage.Offered)
            contact.TextOffer(Voices.Offer(order, GameFacts.NameOf, _rng), order.Asked ? null : Questions.Ask(_lastOrders.ContainsKey(order.Contact)), StillAt(order.Id, Stage.Offered));
        else if (_book.Stage == Stage.Open)
            contact.TextOpen(Voices.Details(order, PlaceName(order.Spot)), StillAt(order.Id, Stage.Open));
    }

    private string? _robbery;

    /// <summary>Robbers and tails, which carry on once the order's over.</summary>
    private void AfterDeals()
    {
        var fight = Robber.Tick();
        if (fight is Robber.Fight.Beaten or Robber.Fight.GotAway)
        {
            LoggerInstance.Msg($"The robber: {fight}.");
            var ending = _robbery == null ? null : fight == Robber.Fight.Beaten ? _book.GiveBack(_robbery) : _book.Keep(_robbery);
            if (ending != null && _robbedOf == ending.RequestId) RobberyOver(ending);
            else if (ending != null) _link.Result = Wire.Write(ending);
            _robbery = null;
        }
        var (end, client) = VipTail.Tick(0.5f, _rng);
        if (end == TailEnd.None) return;
        if (end == TailEnd.LedHome) _book.LedHome();
        VipContact.Find(client)?.TextOnly(Voices.AfterTail(client, end));
    }

    // The other player

    private void GuestTick()
    {
        _order = Wire.ReadOrder(_link.Order);
        if (_replyUntil > 0 && Time.unscaledTime > _replyUntil) ClearReply();
        if (_robbedOf != null && Wire.ReadResult(_link.Result) is { Outcome: Outcome.Returned or Outcome.Kept } ending && ending.RequestId == _robbedOf) RobberyOver(ending);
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

    private void TapReply(VipContact contact, Word word)
    {
        var id = _order?.Contact == contact.Voice.Id ? _order.Id : "";
        if (IsHost) { AnswerText(contact, id, word); return; }
        if (id == "") return;
        LoggerInstance.Msg($"Answering order {id}: {word}.");
        _link.MyReply = Wire.Write(new OfferReply(id, word));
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
        if (_pause.On)
        {
            contact.Say("Not now.");
            Notify(Popups.Paused);
            return;
        }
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
        // The robber went down before this game even heard about the robbery, so there's nothing to take.
        if (result.Outcome == Outcome.Returned) { _talkingTo?.Say("Forget it, I'm out of here."); return; }
        if (!Inventory.Take(_handing!, result.Outcome is Outcome.Robbed or Outcome.Kept))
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
        if (result.Outcome is Outcome.Robbed or Outcome.Kept)
        {
            _robbedOf = result.RequestId;
            _talkingTo?.Say("Cheers for the freebie. Get them!");
            if (result.Outcome == Outcome.Kept) RobberyOver(result);
            return;
        }
        _talkingTo?.Say("Police! Don't move!");
        Lookouts.MakeWanted(GamePlayer.Local);
    }

    private string? _robbedOf;
    private bool _toldNoRoom;

    // On the game of whoever was robbed.
    private void RobberyOver(HandoverResult ending)
    {
        _robbedOf = null;
        if (ending.Outcome == Outcome.Kept)
        {
            Inventory.RobberGone();
            Notify(Popups.RobberGone);
            return;
        }
        Inventory.RobberBeaten();
        _toldNoRoom = false;
        GetBack();
    }

    // The robber's down, so their product goes back to whoever they took it from. Waits for room if there isn't any.
    private void GetBack()
    {
        bool all = Inventory.GiveBack();
        if (all || !_toldNoRoom) Notify(all ? Popups.GotItBack : Popups.NoRoom);
        _toldNoRoom = !all;
        _gettingBack = !all;
    }

    private bool _gettingBack;

    private static void Notify((string Title, string Text) popup) =>
        NotificationsManager.Instance.SendNotification(popup.Title, popup.Text, MessagesApp.Instance.AppIcon, 5f, true);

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
