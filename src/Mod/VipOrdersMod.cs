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
using UnityEngine;
using UnityEngine.InputSystem;
using VipOrders.Core;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

[assembly: MelonInfo(typeof(VipOrders.VipOrdersMod), "VIP Orders", VipOrders.VipOrdersMod.Version, "vitiuaprevot")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace VipOrders;

/// <summary>
/// The host's game makes the orders and decides every handover. The other player's game shows the order and asks.
/// Test keys for the host, if they're on in the settings: F6 takes you to the client or, in a fight, to the robber, Shift+F6 knocks the robber out, F7 an easy order (Calming), Shift+F7 a real one, Ctrl+F7 one in a hurry and a warning from someone, F8 a cop, Shift+F8 a cop who changes the place, F10 a robber, Shift+F10 someone following you, F5 a two-person job, Shift+F5 one where a client is bad, Ctrl+F5 a party, F11 a rat among the regulars, Shift+F11 a fake meetup with them, Ctrl+F11 one with somebody else, F9 writes down where you're standing, Shift+F9 takes you to someone who's hiding, Ctrl+F9 a hitman after you (with Shift, after the other player), Ctrl+F8 a rival dealer (with Shift, he has a bodyguard), Ctrl+F10 a gang's stash.
/// </summary>
public sealed partial class VipOrdersMod : MelonMod
{
    public const string Version = "0.14.2";
    private const float MoveDistance = 45f;

    private readonly System.Random _rng = new();
    private readonly OrderBook _book;
    private readonly CrewLink _link = new(Version);
    private readonly HashSet<string> _answered = new();
    private Dictionary<string, string[]> _lastOrders = new();
    private Trust _trust = new();
    private SharedOrder? _order;
    private string? _waitingFor, _lastError, _lastProblem;
    private float _waitingUntil, _nextTick;
    private int _tryAgainAt;
    private bool _inGame, _ready;
    private readonly Dictionary<string, Meetup> _meetups = new();

    public VipOrdersMod() => _book = new OrderBook(_rng);

    private static bool IsHost => InstanceFinder.IsServer;

    public override void OnInitializeMelon()
    {
        Settings.Load();
        OrderCards.Source = () => _inGame ? Cards.Of(_order, _flyer) : Array.Empty<string>();
        VipContact.HandoverChosen += c => Safely("hand over", () => AskToHandOver(c));
        VipRival.Threatened += () => Safely("tell him to go", ThreatenRival);
        GameFacts.Taken = TakenSpots;
        VipContact.Replied += (c, word) => Safely("reply", () => TapReply(c, word));
    }

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        if (sceneName is not ("Main" or "Menu")) return;
        _inGame = sceneName == "Main";
        _ready = false;
        _book.Clear();
        _lastOrders = new();
        _trust = new();
        _order = null;
        StopWaiting();
        ClearReply();
        _meetups.Clear();
        _down.Clear();
        _marked = null;
        _hidFor = null;
        ForgetRat();
        ForgetParty();
        ForgetRival();
        ForgetHeist();
        ForgetHit();
        VipSales.Forget();
        Lookouts.Forget();
        Robber.Forget();
        Inventory.Forget();
        DealMarkers.Clear();
        CallOuts.Forget();
        _callOutUntil = _nextCallOut = 0;
        _nudges = new();
        _levels = new();
        _pause = new();
        VipTail.Forget();
        Indoors.Forget();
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
            if (keys.f6Key.wasPressedThisFrame && keys.shiftKey.isPressed) Safely("knock the robber out", () => { if (!Robber.KnockOut() && !KnockOutHitman()) Notify(Popups.NoRobber); });
            else if (keys.f6Key.wasPressedThisFrame) Safely("go to the client", GoToClient);
            if (keys.f5Key.wasPressedThisFrame) Safely("start a job", () => { if (keys.ctrlKey.isPressed) { if (MakeRoom() && !StartParty(true)) Notify(Popups.CantYet); } else StartOrder(keys.shiftKey.isPressed ? Test.BadJob : Test.Job); });
            if (keys.f7Key.wasPressedThisFrame) Safely("start an order", () => StartOrder(keys.ctrlKey.isPressed ? Test.Rush : keys.shiftKey.isPressed ? Test.Real : Test.Easy));
            if (keys.f8Key.wasPressedThisFrame && keys.ctrlKey.isPressed) Safely("start a rival", () => { if (MakeRoom() && !StartRival(true, keys.shiftKey.isPressed)) Notify(Popups.CantYet); });
            else if (keys.f8Key.wasPressedThisFrame) Safely("start a cop order", () => StartOrder(keys.shiftKey.isPressed ? Test.MovingSting : Test.Sting));
            if (keys.f10Key.wasPressedThisFrame && keys.shiftKey.isPressed) Safely("start a tail", () => { Hideouts.Tell = true; Notify(VipTail.Follow(GamePlayer.Local, Voices.Stranger.Id, true) ? Popups.Followed : Popups.NotFollowed); });
            else if (keys.f10Key.wasPressedThisFrame && keys.ctrlKey.isPressed) Safely("start a stash", () => { if (MakeRoom() && !StartHeist(true)) Notify(Popups.CantYet); });
            else if (keys.f10Key.wasPressedThisFrame) Safely("start a robbery", () => StartOrder(Test.Setup));
            if (keys.f11Key.wasPressedThisFrame) Safely("start a rat", () => StartRat(keys.shiftKey.isPressed ? RatTest.BaitRat : keys.ctrlKey.isPressed ? RatTest.BaitOther : RatTest.Plant));
            if (keys.f9Key.wasPressedThisFrame && keys.ctrlKey.isPressed) Safely("send a hitman", () => StartHit(keys.shiftKey.isPressed));
            else if (keys.f9Key.wasPressedThisFrame && keys.shiftKey.isPressed) Safely("go to someone hiding", () =>
            {
                if ((Lookouts.Body ?? Robber.Hiding) is not { } hider) { Notify(Popups.NobodyHiding); return; }
                FaceTo(hider, 5f);
            });
            else if (keys.f9Key.wasPressedThisFrame) LoggerInstance.Msg($"You're at {GamePlayer.Local.At():F2}.");
        }
        PartyShow.Animate();
        StashBag.Animate();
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
            _readyAt = Time.unscaledTime;
            _checkButtonsAt = Time.unscaledTime + 10f;
        }
        _link.Tick();
        if (_pause.Tick(_link.VersionProblem(), Time.unscaledTime))
        {
            LoggerInstance.Warning($"Orders are paused. {_link.VersionProblem()}");
            Notify(Popups.Paused);
        }
        if (!IsHost) { GuestTick(); Indoors.TickGuest(); }
        else if (Time.timeScale > 0) HostTick(); // alone, the pause menu stops the game
        StakeoutTick();
        PartyNews();
        RivalNews();
        HeistNews();
        HitNews();
        foreach (var voice in Voices.Regulars.Append(Voices.Stranger)) VipContact.Find(voice.Id)?.ConnectReplies();
        SetTalk();
        ShowMarker();
        ReadCallOuts();
        if (_gettingBack && Time.unscaledTime > _readyAt + 5f) GetBack(); // the game fills the inventory just after loading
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
        Notify(nudge switch
        {
            Nudge.Bonus => Popups.BonusClock,
            Nudge.LastDay => Popups.LastDay(name),
            _ => _order.IsJob && Inventory.Pick(_order with { Amount = _order.Amount * 2 }) == null ? Popups.HalfCarried : Popups.Carrying(name)
        });
    }

    private string? _marked;

    /// <summary>Marks the meetup, or both of a job's, on this player's map while the order is on.</summary>
    private void ShowMarker()
    {
        var open = Settings.Marker && _order is { Stage: Stage.Open } ? _order : null;
        var bait = Settings.Marker && _stakeout is { Spot: not "" } ? _stakeout : null;
        var party = Settings.Marker && _flyer is { On: true } ? _flyer : null;
        var turf = Settings.Marker && _turf is { Going: true, Running: false } ? _turf : null;
        var loot = Settings.Marker && _loot is { On: true, Carrier: "" } ? _loot : null;
        var wanted = open != null ? $"{open.Id} {open.Spot} {open.PartnerSpot}" : bait?.Id ?? (party == null ? "" : $"{party.Id} {party.Open(GameFacts.Now)}");
        wanted += $" {turf?.Id} {loot?.Id} {loot?.Open(GameFacts.Now)}";
        if (_marked == wanted) return;
        DealMarkers.Clear();
        _marked = wanted;
        if (turf != null && GameFacts.Spot(turf.Spot) is { } corner && !DealMarkers.Add(corner.CustomerStandPoint.position, Voices.RivalMarker(turf))) _marked = null;
        if (loot != null && GameFacts.Spot(loot.Spot) is { } stash && !DealMarkers.Add(stash.CustomerStandPoint.position, Voices.StashMarker(loot, loot.Open(GameFacts.Now)))) _marked = null;
        if (open == null)
        {
            if (bait != null && GameFacts.Spot(bait.Spot) is { } there && !DealMarkers.Add(there.CustomerStandPoint.position, Voices.BaitMarker(bait))) _marked = null;
            if (bait == null && party != null && GameFacts.Spot(party.Spot) is { } home && !DealMarkers.Add(home.CustomerStandPoint.position, Voices.PartyMarker(party, party.Open(GameFacts.Now)))) _marked = null;
            return;
        }
        foreach (var order in open.Each())
            if (GameFacts.Spot(order.Spot) is { } spot && !DealMarkers.Add(spot.CustomerStandPoint.position, Voices.Marker(order, GameFacts.NameOf)))
                _marked = null; // too early, so try again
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
        // Not left lying around, or it would come up again for someone who joins later.
        if (_callOutUntil == 0 || Time.unscaledTime < _callOutUntil) return;
        _link.MyCallOut = "";
        _callOutUntil = 0;
    }

    private void ShowCallOut(CallOut call)
    {
        var them = new Vector3(call.X, call.Y, call.Z);
        if (CallOuts.Show(call, Meetups().OrderBy(m => Vector3.Distance(m.position, them)).FirstOrDefault()?.position, PlayerPosition) is not { } popup) return;
        Notify(popup);
        LoggerInstance.Msg($"{Popups.CalledOutBy(call)}: {popup.Text}.");
        if (IsHost) { CheckForRat(call); CheckDoor(call); CheckHitman(call); } // only once, or someone who walks there later would count
    }

    /// <summary>Where the clients of the open order stand.</summary>
    private IEnumerable<Transform> Meetups() => _order is not { Stage: Stage.Open } order ? ((Watching?.Spot ?? (_flyer is { } party && party.Open(GameFacts.Now) ? party.Spot : _loot is { } loot && loot.Open(GameFacts.Now) ? loot.Spot : _turf is { } turf && turf.Selling(GameFacts.Now) ? turf.Spot : null)) is { } where && GameFacts.Spot(where) is { } there ? new[] { there.CustomerStandPoint } : Enumerable.Empty<Transform>())
        : order.Each().Select(o => GameFacts.Spot(o.Spot)).Where(s => s != null).Select(s => s!.CustomerStandPoint).ToList();

    // Host

    private void Restore()
    {
        if (VipSave.Data is not { } saved) return;
        saved.ApplyTo(_book);
        _lastOrders = saved.LastOrders ?? new();
        _trust = new(saved.Trust);
        _rat = new(saved.Rat, _lastOrders.Keys);
        _party = new(saved.Party);
        _rival = new(saved.Rival);
        _heist = new(saved.Heist);
        _hit = new(saved.Hit);
        Inventory.Restore(saved.Owed);
        _gettingBack = saved.Owed is { Length: > 0 };
        LoggerInstance.Msg($"Loaded: level {_book.Progress.Level}, order {_book.Stage}, next order at minute {_book.NextOfferAt} (now {GameFacts.Now}).");
    }

    private void HostTick()
    {
        int now = GameFacts.Now;
        Safely("send anyone idle indoors", Indoors.Tick);
        RestoreButtons();
        foreach (var text in _link.Requests)
            if (Wire.ReadRequest(text) is { } request && _answered.Add(request.RequestId)) _link.SendResult(Answer(request));

        foreach (var text in _link.Replies)
            if (_answered.Add(text) && Wire.ReadReply(text) is { } reply)
            {
                if (reply.Word == Word.Threaten) StartChase();
                else if (reply.Word is Word.Rob or Word.LeaveIt) AnswerHeist(reply.OrderId.Split('#')[0], reply.Word);
                else if (reply.Word is Word.Cater or Word.Skip) AnswerParty(reply.OrderId.Split('#')[0], reply.Word);
                else if (reply.Word is Word.Bait or Word.Turn or Word.CutOff) AnswerRat(reply.OrderId.Split('#')[0], reply.Word);
                else AnswerText(_book.Current is { } o ? VipContact.Find(o.Contact) : null, reply.OrderId, reply.Word);
            }

        if (_pause.On) _book.HoldDeadline(now);
        var change = _book.PassTime(now);
        if (change != Change.None)
        {
            LoggerInstance.Msg($"Order {_book.Current!.Id}: {change}. Level {_book.Progress.Level}.");
            if (change == Change.Missed) { LetDown(_book.Current); Goodbye(_book.Current, Voices.Missed(_book.Current)); }
            else VipContact.Find(_book.Current.Contact)?.TextEnd(Voices.OfferExpired(_book.Current.Contact));
        }
        if (_book.Stage is Stage.None or Stage.Done && _book.NextOfferAt > 0 && now >= _book.NextOfferAt && now >= _tryAgainAt && !_party.Going && !_heist.Going && !TimeManager.SleepInProgress)
            StartOrder(Test.No);
        PartyTick(now);
        RivalTick(now);
        HeistTick(now);
        HitTick(now);
        MaybeMove(now);
        MoveClient(now);
        AfterDeals();
        RatTick(now);
        Publish();
    }

    /// <summary>The order's over. In a job, whoever was the bad one gives themselves away.</summary>
    private static void Goodbye(Order order, string text)
    {
        VipContact.Find(order.Contact)?.TextEnd(null);
        VipContact.Find(order.Speaker)?.TextOnly(text);
    }

    /// <summary>Nobody turned up. Only counts for clients who were real, and still waiting.</summary>
    private void LetDown(Order order)
    {
        if (order.AnyTime || order.Trapped || order.Trap() != null) return;
        foreach (var drop in order.Drops()) _trust.LetDown(drop.Contact);
        Anger(Grudge.Client, order.Contact);
    }

    private void GoToClient()
    {
        if (Robber.Body is { } robber) { FaceTo(robber); return; }
        if (_rival.Test && _rival.Selling(GameFacts.Now) && VipRival.Body is { } rico) { FaceTo(rico.transform); return; }
        if (_hunt != null && _hit.Test && VipHitman.Find(_hit.State.Look)?.Body is { } hitman) { FaceTo(hitman.transform, 3f); return; }
        // The nearest, or a job's other client if you're already at that one.
        var here = GamePlayer.Local.At();
        var stands = Meetups().OrderBy(m => Vector3.Distance(m.position, here)).ToList();
        if (stands.Count == 0) { Notify(_book.Stage == Stage.Offered ? Popups.AnswerFirst : Popups.NobodyWaiting); return; }
        var stand = stands.FirstOrDefault(m => Vector3.Distance(m.position, here) > 10f) ?? stands[0];
        if (_rat.Waiting(GameFacts.Now) || _book.Stage != Stage.Open && !_party.Open(GameFacts.Now) && _heist.Open(GameFacts.Now)) GoToStakeout(stand);
        else FaceTo(stand);
    }

    private static void FaceTo(Transform them, float metres = 2f)
    {
        // The nearest to straight in front of them where you can see them and aren't in or on something.
        for (int step = 0; step < 12; step++)
        {
            var way = Quaternion.Euler(0, (step + 1) / 2 * (step % 2 == 0 ? -30 : 30), 0) * them.forward;
            if (!UnityEngine.AI.NavMesh.SamplePosition(them.position + way * metres, out var hit, 1f, UnityEngine.AI.NavMesh.AllAreas)
                || Mathf.Abs(hit.position.y - them.position.y) > 1.5f || !Hideouts.Sees(hit.position + Vector3.up * 1.6f, them.position + Vector3.up * 1.6f)) continue;
            Go(hit.position + Vector3.up, them.position);
            return;
        }
        Go(them.position + them.forward, them.position);
    }

    private static void Go(Vector3 to, Vector3 lookAt)
    {
        var turn = Quaternion.LookRotation(Vector3.ProjectOnPlane(lookAt - to, Vector3.up));
        PlayerMovement.Instance.Teleport(to, turn, true);
        PlayerMovement.Instance.transform.rotation = turn; // since 0.4.9 the game no longer turns you
    }

    private enum Test { No, Easy, Real, Sting, MovingSting, Setup, Job, BadJob, Rush }

    /// <summary>For the test keys: ends the last test, so a new one can start. A real order, party or fake meetup stays, and a pop-up says so.</summary>
    private bool MakeRoom()
    {
        int now = GameFacts.Now;
        bool real = _book.Stage is Stage.Offered or Stage.Open && !_book.Current!.AnyTime || _party.Going && !_party.State.Test || _heist.Going && !_heist.State.Test || _rat.Bait is { AnyTime: false } || Robber.Fighting || _hunt != null && !_hit.Test;
        if (real)
        {
            LoggerInstance.Msg("There's a real order, party or fake meetup going, or a robber. Finish that first.");
            Notify(Popups.FinishFirst);
            return false;
        }
        var last = _book.Current;
        if (_book.DropTest(now))
        {
            foreach (var drop in last!.Drops()) VipContact.Find(drop.Contact)?.TextEnd(null);
            Lookouts.Release();
            Robber.Leave();
            _hidFor = null;
        }
        VipTail.DropTest();
        if (_party.DropTest(now)) CloseDoor();
        ClearCrowd();
        DropTestRival();
        DropTestHit();
        if (_heist.DropTest(now)) ClearHeist();
        if (_rat.Bait != null)
        {
            _rat.DropBait();
            SendPoliceHome();
        }
        return true;
    }

    private void StartOrder(Test test)
    {
        bool testing = test != Test.No, trap = test is Test.Sting or Test.MovingSting or Test.Setup or Test.BadJob;
        if (_link.VersionProblem() is { } problem)
        {
            if (testing || problem != _lastProblem) LoggerInstance.Warning(problem);
            if (testing) Notify(Popups.CantYet);
            _lastProblem = problem;
            return;
        }
        if (testing ? !MakeRoom() : OrderGoing || _rat.Bait != null || Robber.Fighting) return;
        int now = GameFacts.Now;
        if (!testing)
        {
            _tryAgainAt = now + OrderBook.Day;
            _rat.EndTest(); // real life goes on
            _rat.MaybeStart(_rng, now, Suspects());
            if (_rival.Test) DropTestRival();
        }
        if (!testing && _party.Fancy(_rng, now, Around(false)) && StartParty(false)) return;
        if (!testing && _heist.Fancy(_rng, now, Around(false)) && StartHeist(false)) return;
        if (!testing && _rival.Fancy(_rng, now, Around(false))) StartRival(false);
        var away = Away(now);

        var kitchen = new GameFacts();
        var recipe = OrderMaker.Make(kitchen, Levels.Get(trap ? 1 : _book.Progress.Level), _rng);
        var spot = GameFacts.PickSpot(_rng, testing ? GamePlayer.Local.At() : null);
        var contact = VipContact.Find(trap ? Voices.Stranger.Id : Voices.Pick(_rng, _book.Current?.Contact, away).Id);
        if (recipe == null || spot == null || contact == null)
        {
            LoggerInstance.Warning($"Can't make an order yet (mix: {recipe != null}, place: {spot != null}, client: {contact != null}).");
            if (testing) Notify(Popups.CantYet);
            return;
        }
        if (test is Test.Easy or Test.Job) recipe = OrderMaker.Easy(kitchen, "calming") ?? recipe;
        // A trap takes whatever the host is already carrying.
        if (trap && Inventory.AnyEffect() is { } carried) recipe = recipe with { Wanted = new[] { carried }, Banned = Array.Empty<string>() };

        var id = contact.Voice.Id;
        bool regular = id != Voices.Stranger.Id;
        var far = test is Test.Job or Test.BadJob || !testing && Clients.IsJob(_rng, _book.Progress.Level, GamePlayer.PlayerList.Count) ? GameFacts.PickFar(_rng, spot) : null;
        var partner = far == null ? null : VipContact.Find(Voices.Partner(_rng, id, away).Id);
        bool known = Known(id), partnerKnown = partner != null && Known(partner.Voice.Id);
        var kind = test == Test.BadJob ? _rng.Next(2) == 0 ? Kind.Sting : Kind.Setup
            : test == Test.Setup ? Kind.Setup : trap ? Kind.Sting : testing ? Kind.Real : Clients.Roll(_rng, _book.History, known || partnerKnown, _rat.Cops);
        var (lead, second) = partner == null ? (kind, Kind.Real) : Clients.Split(_rng, kind, known, partnerKnown);
        if (partner != null) recipe = testing ? OrderMaker.Share(recipe, Packages.ForTest(Inventory.SizesWith(recipe.Wanted[0]))) : OrderMaker.Halve(recipe);
        else if (test == Test.Rush || !testing && Clients.IsRush(_rng, _book.Progress.Level)) recipe = OrderMaker.Rush(recipe);
        recipe = recipe with { Pay = _trust.Pay(id, recipe.Pay) };
        bool moves = partner == null && (test == Test.MovingSting || test is Test.No or Test.Real && Clients.Moves(_rng));
        var order = new Order(Guid.NewGuid().ToString("N")[..8], id, recipe.Wanted, recipe.Banned, recipe.Amount, recipe.Pay,
            recipe.Days, spot, lead, now, 0, testing, Clients.SoundsOff(_rng, kind, regular), moves ? GameFacts.PickNext(_rng, spot) : null,
            Partner: partner == null ? null : new Drop(partner.Voice.Id, far!, second));
        if (!_book.Offer(order)) return;
        if (!testing) _rat.Ordered();
        LoggerInstance.Msg($"Order {order.Id} from {contact.Voice.Name}: {order.Amount} x [{string.Join(", ", order.Wanted)}], not [{string.Join(", ", order.Banned)}], ${order.Pay}. "
            + $"One way: {string.Join(" + ", recipe.Ingredients.Prepend(recipe.Product))}.");
        if (partner != null) LoggerInstance.Msg($"It's a job, each: the other client is {partner.Voice.Name}.");
        contact.TextOffer(Voices.Offer(order, kitchen.EffectName, _rng), Questions.Ask(_lastOrders.ContainsKey(id)), true, StillAt(order.Id, Stage.Offered));
        var friend = test == Test.Rush ? Voices.Regulars.First(v => v.Id != id).Id : testing ? null : _trust.Warner(_rng, order, away);
        if (friend != null) VipContact.Find(friend)?.TextOnly(Voices.Warning(friend, _rng));
        Publish();
    }

    // A regular who hasn't bought anything yet is always real.
    private bool Known(string id) => id == Voices.Stranger.Id || _lastOrders.ContainsKey(id);

    private static string Details(Order order) => Voices.Details(order, PlaceName(order.Spot), order.Partner == null ? null : PlaceName(order.Partner.Spot));

    private Func<bool> StillAt(string orderId, Stage stage) => () => _book.Current?.Id == orderId && _book.Stage == stage;

    private static string PlaceName(string spot) => GameFacts.Spot(spot)?.Description ?? "the usual spot";

    private void AnswerText(VipContact? contact, string orderId, Word word)
    {
        var answer = _book.Reply(orderId, word, GameFacts.Now);
        if (answer == Answered.Ignored) return;
        LoggerInstance.Msg($"Reply to order {orderId}: {answer}. Deadline: minute {_book.Current?.Deadline} (now {GameFacts.Now}).");
        var order = _book.Current;
        switch (answer)
        {
            case Answered.TooLate:
                contact?.TextOnly(Voices.TooLate(contact.Voice.Id));
                return;
            case Answered.Asked:
                var last = _lastOrders.TryGetValue(order!.Contact, out var bought) ? bought : null;
                contact?.TextOffer(Questions.Answer(Voices.Get(order.Contact), order.Trap()?.Kind ?? Kind.Real, last, GameFacts.Customers(), GameFacts.Effects(), GameFacts.NameOf, _rng), null, !order.Haggled, StillAt(order.Id, Stage.Offered));
                break;
            case Answered.Raised or Answered.Firm:
                contact?.TextOffer(Voices.Haggled(order!, answer), order!.Asked ? null : Questions.Ask(_lastOrders.ContainsKey(order.Contact)), false, StillAt(order.Id, Stage.Offered));
                break;
            case Answered.Walked:
                contact?.TextEnd(Voices.Haggled(order!, answer));
                break;
            case Answered.Accepted:
                contact?.TextOpen(Details(order!), StillAt(order!.Id, Stage.Open));
                MoveClient(GameFacts.Now);
                break;
            case Answered.Passed:
                contact?.TextEnd(null);
                break;
            case Answered.CalledOff:
                LetDown(order!);
                Goodbye(order!, Voices.CalledOff(order!));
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
        GamePlayer.PlayerList.ToArray().Any(p => p != null && Vector3.Distance(p.At(), point) < metres);

    private string? _hidFor;

    /// <summary>One client is done. If it's a job, the other takes over the chat.</summary>
    private void ClientGone(Order before, VipContact? gone, string? text)
    {
        gone?.TextEnd(text);
        if (_book.Stage != Stage.Open || _book.Current is not { } left || left.Contact == before.Contact) return;
        VipContact.Find(before.Contact)?.TextEnd(null);
        VipContact.Find(left.Contact)?.TextOpen(Voices.StillWaiting(left.Contact, PlaceName(left.Spot)), StillAt(left.Id, Stage.Open));
    }

    /// <summary>Officers or a robber hide while a bad client waits, and leave when the client does.</summary>
    /// <param name="client">The bad client, if they're waiting now.</param>
    private void MoveLookouts(int now, VipContact? client, Vector3 stand)
    {
        var order = _book.Current;
        var kind = order?.Trap()?.Kind;
        var wanted = client != null ? order!.Id : null;
        if (wanted != null && wanted == _hidFor)
        {
            if (kind == Kind.Sting) Lookouts.Hold(stand);
            else if (!Robber.Hold(stand) && _book.GiveUp(now))
            {
                LoggerInstance.Msg("The robber was knocked out before the handover, so the client left.");
                ClientGone(order!, client!, Voices.RobberFound(client!.Voice.Id));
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
        Safely("hide anyone", () => hidden = kind == Kind.Sting ? Lookouts.Hide(stand, _rng) > 0 : Robber.Hide(stand, _rng));
        if (hidden) { _hidFor = wanted; return; }
        // There must always be something to find, so without it the client is real.
        Lookouts.Release();
        Robber.Leave();
        Hideouts.Log("Nobody could hide, so this client is real.");
        _book.TurnReal();
    }

    /// <summary>Brings each client to their meetup during its hours, and lets them go indoors when it's over.</summary>
    private void MoveClient(int now)
    {
        // S1API puts its characters at their starting place a few seconds after loading, which would undo an earlier move.
        if (!S1API.Entities.NPC.CustomNpcsReady) return;
        var order = _book.Current;
        var bait = _rat.Waiting(now) ? _rat.Bait : null;
        var due = bait != null ? new[] { new Drop(bait.Contact, bait.Spot, Kind.Real) } : _party.Open(now) ? _party.State.Guests.Where(g => !Party.IsCrowd(g.Contact)).Select(g => new Drop(g.Contact, _party.State.Spot, Kind.Real)).ToArray() : order != null && _book.Stage == Stage.Open && order.MovesTo == null && OrderBook.MeetingNow(order, now) ? order.Drops() : Array.Empty<Drop>();
        if (_rival.Customer is { } courted && _chase == null && _rival.Selling(now) && due.All(d => d.Contact != courted && d.Spot != _rival.State.Spot)) due = due.Append(new Drop(courted, _rival.State.Spot, Kind.Real)).ToArray();
        foreach (var drop in due) _meetups.TryAdd(drop.Contact, new Meetup());

        var trap = _book.Stage == Stage.Open ? order?.Trap() : null; // a finished order has nobody hiding
        VipContact? bad = null;
        Vector3 badStand = default;
        bool arriving = false;
        foreach (var (id, meetup) in _meetups)
        {
            if (VipContact.Find(id) is not { } client) continue;
            var drop = due.FirstOrDefault(d => d.Contact == id);
            var spot = drop == null ? null : GameFacts.Spot(drop.Spot);
            var stand = spot?.CustomerStandPoint;
            bool party = _party.Open(now) && stand != null;
            bool shopping = id == _rival.Customer && drop?.Spot == _rival.State.Spot;
            if (shopping) party = false;
            var at = stand == null ? default : party ? PlaceOf(id, stand) : shopping ? stand.position + stand.right * 1.5f : stand.position;
            var move = meetup.Next(stand == null ? null : id, drop?.Spot, PartyKeeps(id), stand == null ? 0 : Vector3.Distance(client.Position, at));
            if (move.SendHome != null || move.Bring) Stop(id);
            if (move.SendHome != null) Indoors.Done(client);
            if (stand == null) continue;
            if (move.Bring) Bring(client, spot!, at, party && _floor != null ? _floor.Middle : shopping ? stand.position : stand.position + stand.forward * 2f);
            else GetUp(client);
            // Pushed aside, but not far enough to be put back: they walk.
            if (party && !move.Bring && Time.time > _runUntil && _places.ContainsKey(id) && !IsHere(id) && Body(client) is { IsConscious: true } body && !body.Movement.IsMoving) body.Movement.SetDestination(at);
            if (id != trap?.Contact) continue;
            (bad, badStand, arriving) = (client, stand.position, move.Bring);
        }
        // Officers come once the client is standing there, because their places are measured from the client.
        if (!arriving) MoveLookouts(now, bad, badStand);
    }

    private readonly Dictionary<string, float> _down = new();

    /// <summary>The game leaves people on the ground until everyone sleeps. Someone who's waiting gets up after a while.</summary>
    private void GetUp(VipContact client)
    {
        var native = client.gameObject.GetComponent<Il2CppScheduleOne.NPCs.NPC>();
        if (native == null || native.IsConscious) { _down.Remove(client.Voice.Id); return; }
        if (!_down.TryGetValue(client.Voice.Id, out float since)) _down[client.Voice.Id] = Time.time;
        else if (Time.time > since + 10f) Hideouts.Wake(native);
    }

    private void Bring(VipContact client, Il2CppScheduleOne.Economy.DeliveryLocation spot, Vector3 at, Vector3 watch)
    {
        Indoors.BringOut(client, at);
        client.Movement.FacePoint(watch);
        LoggerInstance.Msg($"{client.Voice.Name} is waiting at {at:F1}: {spot.Description}.");
    }

    /// <summary>Keeps the save and the other player up to date.</summary>
    private void Publish()
    {
        VipSave.Data = SaveData.From(_book, _lastOrders, _trust, _rat, _party, Inventory.Missing(), _rival, _heist, _hit);
        _order = _book.Current is { } o ? SharedOrder.From(o, _book.Stage, _book.Progress.Level) : null;
        var text = _order == null ? "" : Wire.Write(_order);
        if (_link.InCrew && _link.Order != text) _link.Order = text;
        var flyer = Wire.Write(Flyer());
        if (_link.InCrew && _link.Party != flyer) _link.Party = flyer;
        var turf = Wire.Write(SharedRival.Of(_rival, _chase != null, _rivalOver, _rivalCash));
        if (_link.InCrew && _link.Rival != turf) _link.Rival = turf;
        var loot = Wire.Write(SharedHeist.Of(_heist, (int)((_breakIn?.Progress ?? 0) * 20) * 5, _breakIn?.Alarmed == true, _breakIn?.Carrier ?? "", _heistOver));
        if (_link.InCrew && _link.Heist != loot) _link.Heist = loot;
        var danger = Wire.Write(HitNow());
        if (_link.InCrew && _link.Hit != danger) _link.Hit = danger;
        var stakeout = Wire.Write(Stakeout.Of(_rat, _baitOver));
        if (_link.InCrew && _link.Stakeout != stakeout) _link.Stakeout = stakeout;
    }

    private HashSet<string> TakenSpots() => new[] { _rival.Going ? _rival.State.Spot : null, _heist.Going ? _heist.State.Spot : null, _party.Going ? _party.State.Spot : null, _rat.Bait?.Spot }.Where(s => s != null).Select(s => s!).ToHashSet();

    private HandoverResult Answer(HandoverRequest request)
    {
        if (!_pause.On && _party.Going && request.OrderId == _party.Id) return ServeGuest(request);
        if (_pause.On || !AtMeetup(request.Contact))
        {
            LoggerInstance.Msg("Handover refused: orders are paused, or the client isn't ready at the meetup.");
            return new HandoverResult(request.RequestId, request.Seller, Outcome.Refused, 0, 0);
        }
        var before = _book.Current;
        var result = _book.HandOver(request, GameFacts.Now, GameFacts.EffectsOf);
        LoggerInstance.Msg($"Handover: {result}. Level {_book.Progress.Level}.");
        if (result.Outcome == Outcome.Refused) return result;
        var order = _book.Current!;
        var served = VipContact.Find(request.Contact);
        ClientGone(before!, served, null);
        if (result.Outcome == Outcome.Paid && !order.AnyTime && request.Contact != Voices.Stranger.Id)
        {
            _lastOrders[request.Contact] = order.Wanted;
            if (_trust.Served(request.Contact)) served?.TextOnly(Voices.Trusts(request.Contact));
        }
        var seller = GamePlayer.PlayerList.ToArray().FirstOrDefault(p => p != null && p.PlayerCode == result.Seller);
        if (result.Outcome == Outcome.Paid && seller != null && !order.AnyTime && _rat.GetsTail(_rng, request.Contact))
        {
            Hideouts.Tell = false;
            VipTail.Follow(seller, request.Contact);
        }
        if (result.Outcome == Outcome.Robbed && seller != null)
        {
            _robbery = result.RequestId;
            Robber.Attack(seller);
        }
        if (result.Outcome == Outcome.Busted)
        {
            if (!order.AnyTime) Trouble();
            if (seller != null && served != null) Lookouts.Spring(seller, served.Position);
            else LoggerInstance.Warning("Couldn't find the seller to send police after.");
        }
        Publish();
        return result;
    }

    // Someone could walk up to the client at home, or before anyone's hidden. A trap with nobody to find doesn't count.
    private bool AtMeetup(string contact) => _book.Stage != Stage.Open || _book.Current?.Drops().FirstOrDefault(d => d.Contact == contact) is not { } drop
        || (GameFacts.Spot(drop.Spot) is { } spot && (drop.Kind == Kind.Real || _hidFor != null)
            && VipContact.Find(contact) is { } client && Vector3.Distance(client.Position, spot.CustomerStandPoint.position) < 10f);

    private float _readyAt, _checkButtonsAt;

    /// <summary>Once after loading. The game puts every saved button in one chat, because it does that before the clients have their ids.</summary>
    private void RestoreButtons()
    {
        if (_checkButtonsAt == 0 || Time.unscaledTime < _checkButtonsAt || !S1API.Entities.NPC.CustomNpcsReady) return;
        _checkButtonsAt = 0;
        foreach (var voice in Voices.Regulars.Append(Voices.Stranger))
            if (VipContact.Find(voice.Id) is { SentButtons: false } loaded) loaded.TextEnd(null);
        if (_party.State.Phase == Phase.Invited)
        {
            if (VipContact.Find(_party.State.Host) is { SentButtons: false } host && !host.ShowInviteButtons())
                host.TextInvite(Voices.Invite(host.Voice.Id, false, PlaceName(_party.State.Spot), _party.State.Guests, GameFacts.NameOf), StillInvited(_party.Id));
            return;
        }
        if (_heist.State.Phase == Phase.Invited)
        {
            if (VipContact.Find(_heist.State.Teller) is { SentButtons: false } teller && !teller.ShowStashButtons())
                teller.TextStash(Voices.StashTip(teller.Voice.Id, PlaceName(_heist.State.Spot), _heist.State.From / OrderBook.Day == GameFacts.Now / OrderBook.Day), StillTold(_heist.Id));
            return;
        }
        if (_book.Current is not { } order || VipContact.Find(order.Contact) is not { SentButtons: false } contact) return;
        if (_book.Stage == Stage.Offered)
        {
            var question = order.Asked ? null : Questions.Ask(_lastOrders.ContainsKey(order.Contact));
            if (!contact.ShowOfferButtons(question, !order.Haggled)) contact.TextOffer(Voices.Offer(order, GameFacts.NameOf, _rng), question, !order.Haggled, StillAt(order.Id, Stage.Offered));
        }
        else if (_book.Stage == Stage.Open && !contact.ShowOpenButtons())
            contact.TextOpen(Details(order), StillAt(order.Id, Stage.Open));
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
            else if (ending != null) _link.SendResult(ending);
            _robbery = null;
        }
        var (end, client, test) = VipTail.Tick(0.5f, _rng);
        if (end == TailEnd.None) { if (test) Notify(Popups.NotFollowed); return; }
        if (!test)
        {
            if (end == TailEnd.LedHome) _book.LedHome();
            Trouble();
        }
        VipContact.Find(client)?.TextOnly(Voices.AfterTail(client, end));
    }

    // The other player

    private void GuestTick()
    {
        _order = Wire.ReadOrder(_link.Order);
        if (_replyUntil > 0 && Time.unscaledTime > _replyUntil) ClearReply();
        if (_robbedOf != null && Wire.ReadResult(_link.ResultFor(GamePlayer.Local.PlayerCode)) is { Outcome: Outcome.Returned or Outcome.Kept } ending && ending.RequestId == _robbedOf) RobberyOver(ending);
        if (_waitingFor == null) return;
        if (Wire.ReadResult(_link.ResultFor(GamePlayer.Local.PlayerCode)) is { } result && result.RequestId == _waitingFor) Finish(result);
        else if (Time.unscaledTime > _waitingUntil)
        {
            LoggerInstance.Warning("The host didn't answer the handover, so the product goes back.");
            StopWaiting();
            TakeBack();
            _talkingTo?.Say("Something's off. Try me again.");
        }
    }

    // Either player

    private float _replyUntil;

    private void TapReply(VipContact contact, Word word)
    {
        if (word >= Word.Bait)
        {
            if (IsHost && word is Word.Cater or Word.Skip) { AnswerParty(contact.Voice.Id, word); return; }
            if (IsHost && word is Word.Rob or Word.LeaveIt) { AnswerHeist(contact.Voice.Id, word); return; }
            if (IsHost) { AnswerRat(contact.Voice.Id, word); return; }
            // The same words can be sent again another day, so each gets a number of its own.
            _link.MyReply = Wire.Write(new OfferReply($"{contact.Voice.Id}#{Guid.NewGuid():N}", word));
            _replyUntil = Time.unscaledTime + 10f;
            return;
        }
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
        var asked = _order is { Stage: Stage.Open } ? _order.Each() : _flyer?.Order() is { } wish ? new[] { wish } : Array.Empty<SharedOrder>();
        if (asked.FirstOrDefault(o => o.Contact == contact.Voice.Id) is not { } order)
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
        if (!IsHost && !_link.InCrew) { contact.Say("Something's off. Try me again."); return; }
        if (!Inventory.Take(order)) return; // checked just above
        _talkingTo = contact;
        _handing = order;
        var request = new HandoverRequest(Guid.NewGuid().ToString("N")[..8], order.Id, GamePlayer.Local.PlayerCode, order.Amount, products, order.Contact);
        if (IsHost) { Finish(Answer(request)); return; }
        _waitingFor = request.RequestId;
        _waitingUntil = Time.unscaledTime + 30f; // the host may be saving
        _link.MyRequest = Wire.Write(request);
    }

    private void Finish(HandoverResult result)
    {
        StopWaiting();
        LoggerInstance.Msg($"Result for me: {result}");
        if (result.Outcome is Outcome.Refused or Outcome.Returned) TakeBack();
        else Inventory.Settle(result.Outcome is Outcome.Robbed or Outcome.Kept);
        if (result.Outcome == Outcome.Refused) { _talkingTo?.Say("Not now."); return; }
        // The robber went down before this game even heard about the robbery, so there's nothing to take.
        if (result.Outcome == Outcome.Returned) { _talkingTo?.Say("Forget it, I'm out of here."); return; }
        if (result.Outcome == Outcome.Paid)
        {
            Inventory.Pay(result.Pay);
            VipSales.Add(result.Pay);
            _talkingTo?.Say(_talkingTo.Voice.Paid);
            if (result.Pay > _handing!.Pay) Notify(Popups.Bonus(result.Pay - _handing.Pay));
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

    // There was no deal after all.
    private void TakeBack()
    {
        if (Inventory.Undo()) return;
        Notify(Popups.NoRoom);
        _toldNoRoom = _gettingBack = true;
    }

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
