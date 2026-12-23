using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using VipOrders.Core;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

namespace VipOrders;

/// <summary>A regular's party. The host's game runs it; both players can say yes, serve the guests and point out the police.</summary>
public sealed partial class VipOrdersMod
{
    private const float NextGuest = 15f, Arrived = 20f, RaidReach = 25f, RaidLasts = 10f, Circle = 1.9f, SayAgain = 12f;

    private Party _party = new();
    private SharedParty? _flyer;
    private Door? _door;
    private readonly Dictionary<string, Vector3> _places = new();
    private string _placedFor = "", _raid = "", _toldParty = "", _toldUp = "", _toldRaid = "";
    private float _upAt, _raidUntil, _sayAt;
    private int _calls, _toldCalls = -1;

    private void ForgetParty()
    {
        _party = new();
        _flyer = null;
        _door = null;
        _places.Clear();
        _placedFor = _raid = _toldParty = _toldUp = _toldRaid = "";
        _upAt = _raidUntil = _sayAt = 0;
        _calls = 0;
        _toldCalls = -1;
    }

    // Host

    /// <returns>False if it can't be done now.</returns>
    private bool StartParty(bool test)
    {
        if (test && (OrderGoing || _rat.Bait != null || Robber.Fighting))
        {
            LoggerInstance.Msg("There's something else going: an order, a party, a fake meetup or a robber.");
            return false;
        }
        int now = GameFacts.Now;
        var coming = Around(test).OrderBy(_ => _rng.Next()).Take(Party.MostGuests).ToList();
        var spot = GameFacts.PickSpot(_rng, test ? PlayerPosition : null);
        if (coming.Count < Party.FewestGuests || spot == null || VipContact.Find(coming[0]) is not { } host) return false;
        var kitchen = new GameFacts();
        var guests = new List<Guest>();
        foreach (var id in coming)
        {
            if (Wish(kitchen, test, guests) is not { } wish) { LoggerInstance.Warning("Can't make up what the guests want yet."); return false; }
            guests.Add(new Guest(id, wish.Wanted, wish.Banned, wish.Amount, _trust.Pay(id, wish.Pay * 6 / 5)));
        }
        if (!_party.Invite(host.Voice.Id, spot, guests.ToArray(), now, test)) return false;
        CloseDoor();
        _calls = 0;
        _upAt = 0;
        LoggerInstance.Msg($"{host.Voice.Name} is having a party, minute {_party.State.From} to {_party.State.Until} (now {now}). "
            + string.Join("; ", guests.Select(g => $"{g.Contact}: {g.Amount} x [{string.Join(", ", g.Wanted)}], not [{string.Join(", ", g.Banned)}], ${g.Pay}")));
        var text = Voices.Invite(host.Voice.Id, test, PlaceName(spot), _party.State.Guests, GameFacts.NameOf);
        if (test) host.TextOnly(text); else host.TextInvite(text, StillInvited(_party.Id));
        Publish();
        return true;
    }

    private List<string> Around(bool everyone)
    {
        var away = _rat.Away(GameFacts.Now);
        return Voices.Regulars.Select(v => v.Id).Where(id => (everyone || _lastOrders.ContainsKey(id)) && !away.Contains(id)).ToList();
    }

    /// <summary>A small order, different from everyone else's if there's enough choice. A test takes what the host is carrying.</summary>
    private Recipe? Wish(GameFacts kitchen, bool test, List<Guest> others)
    {
        if (test)
        {
            var easy = OrderMaker.Easy(kitchen, "calming") ?? OrderMaker.Make(kitchen, Levels.Get(1), _rng);
            if (easy != null && Inventory.AnyEffect() is { } carried) easy = easy with { Wanted = new[] { carried }, Banned = Array.Empty<string>() };
            return easy == null ? null : OrderMaker.Share(easy, 2);
        }
        Recipe? wish = null;
        for (int i = 0; i < 10; i++)
        {
            wish = OrderMaker.Make(kitchen, Levels.Get(Math.Min(_book.Progress.Level, 3)), _rng);
            if (wish == null || !others.Any(o => o.Wanted.ToHashSet().SetEquals(wish.Wanted))) break;
        }
        return wish == null ? null : OrderMaker.Halve(wish);
    }

    private Func<bool> StillInvited(string id) => () => _party.Id == id && _party.State.Phase == Phase.Invited;

    private void AnswerParty(string id, Word word)
    {
        int now = GameFacts.Now;
        if (_pause.On || id != _party.State.Host || !_party.Answer(word, now)) return;
        LoggerInstance.Msg($"The party: {word}.");
        VipContact.Find(id)?.TextEnd(word == Word.Cater ? Voices.PartyOn(id) : null);
        if (word == Word.Skip) _book.Rest(now);
        Publish();
    }

    private void PartyTick(int now)
    {
        if (_raid != "" && Time.unscaledTime > _raidUntil) _raid = "";
        if (_pause.On) return;
        var ending = _party.PassTime(now);
        if (ending != Ending.None) PartyOver(ending, now);
        if (!_party.Open(now) || GameFacts.Spot(_party.State.Spot) is not { } spot) return;
        var stand = spot.CustomerStandPoint.position;
        if (_party.Up == null && Time.unscaledTime >= _upAt && (_upAt > 0 || AnyoneWithin(Arrived, stand)) && _party.CallUp(_rng, now) is { } up)
            LoggerInstance.Msg($"{Voices.Get(up).Name} wants an order.");
        if (_party.Served == 0) return;
        _door ??= new Door(Party.Visits(_rat.Cops, _party.State.Guests.Any(g => g.Contact == _rat.Who)), _rng, Time.unscaledTime);
        WatchDoor(stand, now);
    }

    private void WatchDoor(Vector3 stand, int now)
    {
        float time = Time.unscaledTime;
        switch (_door!.Tick(time, Lookouts.Awake is { } cop ? Vector3.Distance(cop.position, stand) : null))
        {
            case Knock.Send:
                Hideouts.Tell = _party.State.Test;
                bool sent = false;
                if (VipContact.Find(_party.State.Host) is { } host) Safely("send an officer", () => sent = Lookouts.Hide(host, stand, _rng, 1) > 0);
                if (!sent) { _door.Skip(time); Lookouts.Release(); return; }
                _door.Sent(time);
                Lookouts.WalkTo(stand);
                LoggerInstance.Msg("An officer is on his way to the party.");
                if (GamePlayer.PlayerList.Count == 1) Notify(Popups.CopComing);
                break;
            case Knock.GiveUp:
                LoggerInstance.Msg("The officer didn't make it to the party.");
                Lookouts.Release();
                break;
            case Knock.Raid:
                RaidParty(stand, now);
                break;
            default:
                if (_door.Coming) Lookouts.WalkTo(stand);
                break;
        }
    }

    private void RaidParty(Vector3 stand, int now)
    {
        if (!_party.Raid(now)) return;
        LoggerInstance.Msg("The police raided the party.");
        _raid = _party.State.Spot;
        _raidUntil = Time.unscaledTime + RaidLasts;
        var near = GamePlayer.PlayerList.ToArray().Where(p => p != null && Vector3.Distance(p.transform.position, stand) < RaidReach)
            .OrderBy(p => Vector3.Distance(p.transform.position, stand)).FirstOrDefault();
        if (near != null) Lookouts.Spring(near, stand);
        CloseDoor();
        VipContact.Find(_party.State.Host)?.TextOnly(Voices.PartyRaided(_party.State.Host));
        if (_party.State.Test) return;
        Trouble();
        _book.Rest(now);
    }

    /// <summary>Either player pointed at someone. If it's the officer coming over, everyone goes quiet and he leaves.</summary>
    private void CheckDoor(CallOut call)
    {
        if (_door is not { Coming: true } || !call.Cop || !Lookouts.IsHiding(new Vector3(call.X, call.Y, call.Z)) || !_door.CallOut(Time.unscaledTime)) return;
        LoggerInstance.Msg("The officer was called out, so he left.");
        Lookouts.WalkOff();
        _calls++;
        Publish();
    }

    private HandoverResult ServeGuest(HandoverRequest request)
    {
        int now = GameFacts.Now;
        var refused = new HandoverResult(request.RequestId, request.Seller, Outcome.Refused, 0, 0);
        if (VipContact.Find(request.Contact) is not { } guest || GameFacts.Spot(_party.State.Spot) is not { } spot
            || Vector3.Distance(guest.Position, spot.CustomerStandPoint.position) > 10f) return refused;
        var result = _party.HandOver(request, now, GameFacts.EffectsOf);
        LoggerInstance.Msg($"Party handover: {result}. {_party.Served} of {_party.State.Guests.Length} served.");
        if (result.Outcome != Outcome.Paid) return result;
        _upAt = Time.unscaledTime + NextGuest;
        if (!_party.State.Test) _lastOrders[request.Contact] = _party.State.Guests.First(g => g.Contact == request.Contact).Wanted;
        if (!_party.Going) PartyOver(Ending.None, now);
        Publish();
        return result;
    }

    /// <param name="ending">None when everyone was served.</param>
    private void PartyOver(Ending ending, int now)
    {
        var party = _party.State;
        LoggerInstance.Msg($"The party's over: {(ending == Ending.None ? "everyone was served" : ending)}.");
        CloseDoor();
        var host = VipContact.Find(party.Host);
        switch (ending)
        {
            case Ending.Expired: host?.TextEnd(Voices.PartyExpired(party.Host)); break;
            case Ending.NoShow: host?.TextOnly(Voices.PartyMissed(party.Host)); break;
            case Ending.Over: host?.TextOnly(Voices.PartyHalf(party.Host)); break;
            default: host?.TextOnly(Voices.PartyThanks(party.Host)); break;
        }
        if (party.Test) return;
        if (ending == Ending.NoShow) _trust.LetDown(party.Host);
        if (ending == Ending.None)
            foreach (var guest in party.Guests) _trust.Served(guest.Contact);
        _book.Rest(now);
    }

    private void CloseDoor()
    {
        if (_door == null) return;
        Lookouts.Release();
        _door = null;
    }

    /// <summary>Where a guest stands: the host at the deal spot, the others around the same circle, leaving the front open.</summary>
    private Vector3 PlaceOf(string id, Transform stand)
    {
        if (_placedFor != _party.Id)
        {
            _places.Clear();
            _placedFor = _party.Id;
            var middle = stand.position + stand.forward * Circle;
            var angles = new Queue<int>(new[] { 90, -90, 135, -135, 45, -45 });
            foreach (var guest in _party.State.Guests)
            {
                var place = stand.position;
                while (guest.Contact != _party.State.Host && angles.Count > 0)
                {
                    var want = middle + Quaternion.Euler(0, angles.Dequeue(), 0) * stand.forward * Circle;
                    if (!NavMesh.SamplePosition(want, out var hit, 0.8f, NavMesh.AllAreas) || _places.Values.Any(p => Vector3.Distance(p, hit.position) < 1f)
                        || !Hideouts.Sees(middle + Vector3.up * 1.2f, hit.position + Vector3.up * 1.2f)) continue;
                    place = hit.position;
                    break;
                }
                if (guest.Contact != _party.State.Host && place == stand.position) place += stand.right * (0.9f * _places.Count); // no room, so in a row
                _places[guest.Contact] = place;
            }
        }
        return _places.TryGetValue(id, out var at) ? at : stand.position;
    }

    // Either player

    /// <summary>Tells this player what's new at the party.</summary>
    private void PartyNews()
    {
        _flyer = IsHost ? SharedParty.Of(_party, _calls, _raid) : Wire.ReadParty(_link.Party);
        // Just after loading, nobody can speak yet and the screen hides the pop-ups.
        if (_flyer is not { } p || Time.unscaledTime < _readyAt + 5f) return;
        if (p.Open(GameFacts.Now) && p.Id != _toldParty) { _toldParty = p.Id; Notify(Popups.PartyStarted(Voices.Get(p.Host).Name)); }
        if (p.Up != _toldUp)
        {
            _toldUp = p.Up;
            _sayAt = 0;
            if (p.Up != "") Notify(Popups.WantsOrder(Voices.Get(p.Up).Name));
        }
        if (p.Order() is { } order && Time.unscaledTime >= _sayAt)
        {
            _sayAt = Time.unscaledTime + SayAgain;
            VipContact.Find(order.Contact)?.Say(Voices.MyTurn(order.Contact, order.Wanted, GameFacts.NameOf));
        }
        if (_toldCalls >= 0 && p.Calls > _toldCalls) Notify(Popups.CopLeft);
        _toldCalls = p.Calls;
        if (p.Raid == _toldRaid) return;
        _toldRaid = p.Raid;
        if (GameFacts.Spot(p.Raid) is not { } spot) return;
        Notify(Popups.Raid);
        if (Vector3.Distance(PlayerPosition, spot.CustomerStandPoint.position) < RaidReach) Lookouts.MakeWanted(GamePlayer.Local);
    }
}
