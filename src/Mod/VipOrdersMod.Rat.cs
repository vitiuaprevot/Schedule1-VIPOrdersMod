using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using VipOrders.Core;

namespace VipOrders;

/// <summary>The rat and the fake meetups. The host's game runs them; both players can send the replies and point out the officers.</summary>
public sealed partial class VipOrdersMod
{
    private const float TooClose = 12f, WatchFrom = 24f, GossipDelay = 20f, ButtonDelay = 3f;

    private Rat _rat = new();
    private Stakeout? _stakeout;
    private readonly Dictionary<string, bool> _ratButtons = new(); // true: what to do with the rat, false: set up a fake meetup
    private float _gossipAt, _ratButtonsAt;
    private bool _police;
    private string _toldStakeout = "", _toldInPlace = "", _toldCaught = "", _baitOver = "";
    private string? _toldOver;

    private void ForgetRat()
    {
        _rat = new();
        _stakeout = null;
        _ratButtons.Clear();
        _gossipAt = _ratButtonsAt = 0;
        _police = false;
        _toldStakeout = _toldInPlace = _toldCaught = _baitOver = "";
        _toldOver = null;
    }

    private string[] Suspects() => Voices.Regulars.Select(v => v.Id).Where(id => (_rat.Test || _lastOrders.ContainsKey(id)) && !_rival.Away(GameFacts.Now).Contains(id)).ToArray();

    private bool OrderGoing => _book.Stage is Stage.Offered or Stage.Open || _party.Going || _heist.Going;

    // Host

    private void RatTick(int now)
    {
        if (_rat.PassTime(now) is { } over)
        {
            LoggerInstance.Msg("The fake meetup is over. Nobody pointed out an officer.");
            _baitOver = over.Id + ":quiet";
            // While orders are paused nobody could do anything about it.
            if (!over.AnyTime && !_pause.On) _trust.LetDown(over.Contact);
            VipContact.Find(over.Contact)?.TextOnly(_pause.On ? Voices.CantCome(over.Contact) : Voices.Get(over.Contact).Missed);
        }
        else if (_rat.Waiting(now)) Watch(_rat.Bait!);
        if (_police && !_rat.Waiting(now)) SendPoliceHome();
        if (!OrderGoing)
        {
            bool trouble = _gossipAt > 0 && Time.unscaledTime >= _gossipAt;
            if (trouble) _gossipAt = 0;
            if (_rat.Bait == null && _rat.Gossip(_rng, Suspects(), trouble) is { } rumour)
                VipContact.Find(rumour.Teller)?.TextOnly(Voices.Gossip(rumour.Teller, rumour.Suspect, _rng));
        }
        ShowRatButtons();
    }

    /// <summary>Something went wrong, so someone may have a theory about it in a moment.</summary>
    private void Trouble() => _gossipAt = Time.unscaledTime + GossipDelay;

    private void Watch(Bait bait)
    {
        if (VipContact.Find(bait.Contact) is not { } suspect || GameFacts.Spot(bait.Spot) is not { } spot) return;
        var stand = spot.CustomerStandPoint.position;
        if (Vector3.Distance(suspect.Position, stand) > 10f) return; // on the way
        if (AnyoneWithin(TooClose, stand))
        {
            LoggerInstance.Msg("Someone got too close, so the fake meetup is over.");
            _baitOver = bait.Id + ":close";
            suspect.TextOnly(Voices.SawYou(bait.Contact));
            _rat.DropBait();
            return;
        }
        if (!_rat.PoliceCome) return;
        if (_police) { Lookouts.Hold(stand); return; }
        Hideouts.Tell = bait.AnyTime;
        Safely("hide anyone", () => _police = Lookouts.Hide(suspect, stand, _rng) > 0);
        if (_police) return;
        // A quiet night has to mean something, so without police there's no meetup.
        LoggerInstance.Msg("The fake meetup was called off.");
        _baitOver = bait.Id + ":off";
        suspect.TextOnly(Voices.CantCome(bait.Contact));
        _rat.DropBait();
    }

    private void SendPoliceHome()
    {
        Lookouts.Release();
        _police = false;
    }

    /// <summary>Either player pointed at someone. An officer hiding at the fake meetup is the proof.</summary>
    private void CheckForRat(CallOut call)
    {
        if (!_police || !call.Cop || !Lookouts.IsHiding(new Vector3(call.X, call.Y, call.Z)) || !_rat.Catch(GameFacts.Now)) return;
        LoggerInstance.Msg($"{Voices.Get(_rat.Who!).Name} is the rat.");
        SendPoliceHome();
        VipContact.Find(_rat.Who!)?.TextOnly(Voices.Cornered(_rat.Who!));
        _ratButtonsAt = Time.unscaledTime + ButtonDelay;
        Publish();
    }

    private void AnswerRat(string id, Word word)
    {
        if (_pause.On)
        {
            // The game took the buttons away with the tap, so they're put back.
            _ratButtons.Remove(id);
            _ratButtonsAt = Time.unscaledTime + ButtonDelay;
            return;
        }
        if (VipContact.Find(id) is not { } contact) return;
        int now = GameFacts.Now;
        if (word == Word.Bait)
        {
            if (OrderGoing || !_rat.CanBait(id, Suspects())) return;
            var spot = _rat.Test ? TestSpot() : GameFacts.PickSpot(_rng);
            if (spot == null) { contact.TextOnly(Voices.CantCome(id)); return; }
            if (!_rat.SetBait(id, spot, now, Suspects(), _rat.Test)) return;
            LoggerInstance.Msg($"A fake meetup with {contact.Voice.Name}, minute {_rat.Bait!.From} to {_rat.Bait.Until} (now {now}).");
            contact.TextOnly(Voices.Comes(id, _rat.Test ? null : _rat.Bait.From / OrderBook.Day == now / OrderBook.Day, PlaceName(spot)));
        }
        else if (id == _rat.Who && _rat.Test is var test && _rat.Decide(word, now) != null)
        {
            if (word == Word.CutOff && !test) { _trust.Forget(id); Anger(Grudge.Rat, id); }
            LoggerInstance.Msg($"{contact.Voice.Name}: {word}.");
            contact.TextEnd(Voices.Decided(id, word));
        }
        else return;
        _ratButtonsAt = Time.unscaledTime + ButtonDelay;
        Publish();
    }

    // Near, but not so near that a player's already standing on it.
    private string? TestSpot() => GameFacts.PickSpot(_rng, PlayerPosition) is { } near ? GameFacts.PickNext(_rng, near) ?? near : null;

    /// <summary>Puts the replies in each chat, and takes them out when they don't apply. The game doesn't keep them after loading.</summary>
    private void ShowRatButtons()
    {
        if (_checkButtonsAt > 0 || !S1API.Entities.NPC.CustomNpcsReady) return;
        var wanted = new Dictionary<string, bool>();
        if (_rat.Caught) wanted[_rat.Who!] = true;
        else if (!OrderGoing)
            foreach (var id in Suspects().Where(id => _rat.CanBait(id, Suspects()))) wanted[id] = false;
        foreach (var id in _ratButtons.Where(b => !wanted.TryGetValue(b.Key, out bool fate) || fate != b.Value).Select(b => b.Key).ToList())
        {
            _ratButtons.Remove(id);
            // An order in this chat has its own replies.
            if (!(OrderGoing && _book.Current?.Contact == id && _book.Stage == Stage.Open)) VipContact.Find(id)?.TextEnd(null);
            _ratButtonsAt = Math.Max(_ratButtonsAt, Time.unscaledTime + ButtonDelay);
        }
        if (Time.unscaledTime < _ratButtonsAt) return;
        foreach (var (id, fate) in wanted)
            if (!_ratButtons.ContainsKey(id) && VipContact.Find(id) is { } contact)
            {
                contact.ShowRatButtons(fate);
                _ratButtons[id] = fate;
            }
    }

    private enum RatTest { Plant, BaitRat, BaitOther }

    private void StartRat(RatTest test)
    {
        if (!MakeRoom()) return;
        var ids = Voices.Regulars.Select(v => v.Id).Where(id => id != _rat.Saved.Agent && !_rat.Saved.Gone.ContainsKey(id)).ToArray();
        if (ids.Length == 0) { Notify(Popups.CantYet); return; }
        if (_rat.Bait != null || !_rat.Test || _rat.Who == null || _rat.Caught)
        {
            SendPoliceHome();
            _rat.Plant(ids[_rng.Next(ids.Length)]);
        }
        var rat = _rat.Who!;
        LoggerInstance.Msg($"Test: {Voices.Get(rat).Name} is the rat. Fake meetups start straight away. Do them before 9pm: after that there's a curfew.");
        Notify(Popups.TestRat(Voices.Get(rat).Name));
        if (test == RatTest.Plant)
        {
            if (_rat.Gossip(_rng, ids, true) is { } rumour) VipContact.Find(rumour.Teller)?.TextOnly(Voices.Gossip(rumour.Teller, rumour.Suspect, _rng));
            Publish();
            return;
        }
        var other = Suspects().FirstOrDefault(id => id != rat && _rat.CanBait(id, Suspects()));
        AnswerRat(test == RatTest.BaitRat || other == null ? rat : other, Word.Bait);
    }

    /// <summary>For the test key: somewhere to watch from.</summary>
    private void GoToStakeout(Transform stand)
    {
        for (int step = 0; step < 12; step++)
        {
            var way = Quaternion.Euler(0, step * 30, 0) * stand.forward;
            if (!NavMesh.SamplePosition(stand.position + way * WatchFrom, out var hit, 3f, NavMesh.AllAreas) || Vector3.Distance(hit.position, stand.position) < TooClose + 4f) continue;
            if (step < 11 && !Hideouts.Sees(hit.position + Vector3.up * 1.6f, stand.position + Vector3.up * 1.6f)) continue;
            Il2CppScheduleOne.PlayerScripts.PlayerMovement.Instance.Teleport(hit.position + Vector3.up, Quaternion.LookRotation(-way), true);
            return;
        }
        LoggerInstance.Msg("There's no good place to watch from.");
    }

    // Either player

    private Vector3 PlayerPosition => Il2CppScheduleOne.PlayerScripts.Player.Local.transform.position;

    /// <summary>Tells this player what's new about the rat.</summary>
    private void StakeoutTick()
    {
        _stakeout = IsHost ? Stakeout.Of(_rat, _baitOver) : Wire.ReadStakeout(_link.Stakeout);
        if (_stakeout is not { } s) return;
        if (s.Spot != "" && s.Id != _toldStakeout) { _toldStakeout = s.Id; Notify(Popups.Stakeout); }
        if (Watching is { } now && now.Id != _toldInPlace) { _toldInPlace = now.Id; Notify(Popups.InPlace(Voices.Get(now.Contact).Name, Settings.CallOutKey.ToString())); }
        if (_toldOver != null && s.Over != _toldOver && s.Over != "") Notify(Popups.StakeoutOver(s.Over));
        _toldOver = s.Over;
        if (s.Caught != _toldCaught)
        {
            _toldCaught = s.Caught;
            if (s.Caught != "") Notify(Popups.CaughtRat(Voices.Get(s.Caught).Name));
        }
    }

    /// <summary>The fake meetup, if the suspect's there now.</summary>
    private Stakeout? Watching => _stakeout is { Spot: not "" } s && GameFacts.Now >= s.From && GameFacts.Now < s.Until ? s : null;

    /// <summary>What each client says when a player talks to them.</summary>
    private void SetTalk()
    {
        foreach (var id in Voices.Regulars.Concat(Voices.Crowd).Select(v => v.Id).Append(Voices.Stranger.Id))
            VipContact.Find(id)?.SetTalk(_order is { Stage: Stage.Open } order && order.Each().Any(o => o.Contact == id) || _flyer?.Order()?.Contact == id);
    }
}
