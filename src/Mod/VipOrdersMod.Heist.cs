using System;
using System.Linq;
using UnityEngine;
using VipOrders.Core;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

namespace VipOrders;

/// <summary>A gang's stash. The host's game runs the guards; both players can say yes, keep watch and grab it.</summary>
public sealed partial class VipOrdersMod
{
    private Heist _heist = new();
    private BreakIn? _breakIn;
    private readonly Guards _guards = new();
    private SharedHeist? _loot;
    private string _heistOver = "", _toldStash = "", _toldTaking = "", _toldCarrier = "";
    private string? _toldHeistOver;
    private bool _toldAlarm;
    private float _placeAt, _stashAskAt, _nearAt;
    private int _placeTries;

    private void ForgetHeist()
    {
        _heist = new();
        _breakIn = null;
        _guards.Forget();
        _loot = null;
        _heistOver = _toldStash = _toldTaking = _toldCarrier = "";
        _toldHeistOver = null;
        _toldAlarm = false;
        _placeAt = _stashAskAt = _nearAt = 0;
        _placeTries = 0;
        StashBag.Clear();
    }

    // Host

    /// <returns>False if it can't be done now.</returns>
    private bool StartHeist(bool test)
    {
        int now = GameFacts.Now, level = _book.Progress.Level;
        var around = Around(test);
        var products = new GameFacts().Products;
        if (around.Count == 0 || products.Count == 0 || (test ? TestSpot() : GameFacts.PickSpot(_rng)) is not { } spot
            || VipContact.Find(around[_rng.Next(around.Count)]) is not { } teller) return false;
        if (!_heist.Offer(teller.Voice.Id, spot, products[_rng.Next(products.Count)], 4 + 2 * level, 300 + 100 * level, now, test)) return false;
        LoggerInstance.Msg($"{teller.Voice.Name} knows about a stash, minute {_heist.State.From} to {_heist.State.Until} (now {now}): {PlaceName(spot)}.");
        var text = Voices.StashTip(teller.Voice.Id, PlaceName(spot), test ? null : _heist.State.From / OrderBook.Day == now / OrderBook.Day);
        if (test) teller.TextOnly(text); else teller.TextStash(text, StillTold(_heist.Id));
        Publish();
        return true;
    }

    private Func<bool> StillTold(string id) => () => _heist.Id == id && _heist.State.Phase == Phase.Invited;

    private void AnswerHeist(string id, Word word)
    {
        int now = GameFacts.Now;
        if (id != _heist.State.Teller) return;
        if (_pause.On) { _stashAskAt = Time.unscaledTime + ButtonDelay; return; } // the tap took the buttons away
        if (!_heist.Answer(word, now)) return;
        LoggerInstance.Msg($"The stash: {word}.");
        VipContact.Find(id)?.TextEnd(word == Word.Rob ? Voices.StashOn(id) : null);
        if (word == Word.LeaveIt) _book.Rest(now);
        Publish();
    }

    private void HeistTick(int now)
    {
        if (_stashAskAt > 0 && Time.unscaledTime > _stashAskAt)
        {
            _stashAskAt = 0;
            if (_heist.State.Phase == Phase.Invited) VipContact.Find(_heist.State.Teller)?.ShowStashButtons();
        }
        if (!_heist.Going) return;
        var stand = GameFacts.Spot(_heist.State.Spot)?.CustomerStandPoint;
        bool busy = _breakIn != null && stand != null && (_breakIn.Carrier != null || AnyoneWithin(45f, stand.position));
        if (_pause.On && _breakIn == null)
        {
            if (_heist.Hold(now)) LoggerInstance.Msg("Orders are paused, so the stash is there tomorrow.");
            return;
        }
        var teller = VipContact.Find(_heist.State.Teller);
        switch (_heist.PassTime(now, busy))
        {
            case HeistEnd.Expired:
                teller?.TextEnd(Voices.StashGone(_heist.State.Teller));
                _book.Rest(now);
                Publish();
                return;
            case HeistEnd.TooLate:
                HeistOver("gone", "", now);
                return;
        }
        if (stand == null || _breakIn == null && !_heist.Open(now)) return;
        if (_breakIn == null) { Guard(stand.position, now); return; }

        var players = Players();
        var thieves = players.Select(p => new Thief(p.PlayerCode, Vector3.Distance(p.transform.position, stand.position), !_breakIn.Alarmed && _guards.Notice(p), IsDown(p), _guards.Metres(p.transform.position))).ToList();
        var step = _breakIn.Tick(0.5, thieves, _guards.Awake, !_breakIn.Alarmed && _guards.Fight);
        switch (step)
        {
            case Step.Spotted: LoggerInstance.Msg("The guards saw someone."); break;
            case Step.Calm: LoggerInstance.Msg("The guards calmed down."); _guards.CalmDown(); break;
            case Step.Taken: LoggerInstance.Msg("Someone took the stash."); break;
            case Step.Away: HeistOver("won", _breakIn.Carrier!, now); return;
            case Step.Lost: HeistOver("lost", "", now); return;
        }
        if (_breakIn.Alarmed) _guards.Attack(players.Where(p => !IsDown(p) && Vector3.Distance(p.transform.position, stand.position) < 90f).ToArray());
        else _guards.Patrol(stand.position);
    }

    /// <summary>Puts the guards there, before anyone's close enough to see it if possible.</summary>
    private void Guard(Vector3 stand, int now)
    {
        if (_placeAt == 0) _placeAt = Time.time;
        if (Time.time < _placeAt || !_heist.State.Test && AnyoneWithin(40f, stand) && Time.time < _placeAt + 15f) return;
        if (_guards.Place(stand, 2, 4.5f, 8.5f) > 0)
        {
            LoggerInstance.Msg($"{_guards.Count} guards are at the stash.");
            _breakIn = new BreakIn();
            return;
        }
        _placeAt = Time.time + 5f;
        if (++_placeTries < 6) return;
        // Without guards it'd be a present, so it isn't there.
        LoggerInstance.Msg("No guards could come, so there's no stash.");
        HeistOver("gone", "", now);
    }

    private void HeistOver(string how, string carrier, int now)
    {
        var s = _heist.State;
        _heist.Finish(now);
        LoggerInstance.Msg($"The stash: {how}.");
        _heistOver = $"{s.Id}:{how}:{carrier}";
        ClearHeist();
        VipContact.Find(s.Teller)?.TextOnly(how switch { "won" => Voices.StashWon(s.Teller), "lost" => Voices.StashLost(s.Teller), _ => Voices.StashGone(s.Teller) });
        if (!s.Test) _book.Rest(now);
        if (!s.Test && how == "won") Anger(Grudge.Stash);
        Publish();
    }

    private void ClearHeist()
    {
        _breakIn = null;
        _placeAt = 0;
        _placeTries = 0;
        _guards.Leave();
    }

    // Either player

    /// <summary>Shows the stash, and tells this player what's new about it.</summary>
    private void HeistNews()
    {
        _loot = IsHost ? SharedHeist.Of(_heist, (int)((_breakIn?.Progress ?? 0) * 20) * 5, _breakIn?.Alarmed == true, _breakIn?.Carrier ?? "", _heistOver) : Wire.ReadHeist(_link.Heist);
        if (_loot is not { } h) return;
        bool there = h.Open(GameFacts.Now) && h.Carrier == "";
        StashBag.Set(there ? h.Spot : "", h.Progress > 0 ? $"{h.Progress}%" : "");
        if (Time.unscaledTime < _readyAt + 5f) return;
        var stand = there || h.Alarm ? GameFacts.Spot(h.Spot)?.CustomerStandPoint : null;
        float metres = stand == null ? 999f : Vector3.Distance(PlayerPosition, stand.position);
        if (there && metres < 50f && _toldStash != h.Id) { _toldStash = h.Id; Notify(Popups.StashOpen); }
        if (there && h.Progress > 0 && metres < 60f)
        {
            bool grabbing = metres <= 3f;
            if (_toldTaking != h.Id)
            {
                _toldTaking = h.Id;
                Notify(!grabbing ? Popups.StashCover : Popups.StashTake);
                if (grabbing && GamePlayer.PlayerList.Count > 1 && !Players().Any(p => p != GamePlayer.Local && Vector3.Distance(p.transform.position, stand!.position) < 40f)) Notify(Popups.StashSlow);
            }
            else if (!h.Alarm && Time.unscaledTime > _nearAt && ThugNear(stand!.position)) { _nearAt = Time.unscaledTime + 6f; Notify(Popups.GuardNear); }
        }
        if (h.Carrier != _toldCarrier)
        {
            _toldCarrier = h.Carrier;
            if (h.Carrier != "") Notify(h.Carrier == GamePlayer.Local.PlayerCode ? Popups.StashCarry : Popups.StashFriend);
        }
        if (h.Alarm != _toldAlarm)
        {
            _toldAlarm = h.Alarm;
            if (h.Carrier == "" && h.On) Notify(h.Alarm ? Popups.StashSpotted : Popups.StashCalm);
        }
        if (_toldHeistOver == null) { _toldHeistOver = h.Over; return; }
        if (h.Over == _toldHeistOver) return;
        _toldHeistOver = h.Over;
        var parts = h.Over.Split(':');
        if (parts.Length != 3) return;
        if (parts[1] != "won") { Notify(parts[1] == "lost" ? Popups.StashLost : Popups.StashGone); return; }
        Notify(Popups.StashAway(h.Cash));
        Inventory.Pay(h.Cash);
        if (parts[2] != GamePlayer.Local.PlayerCode) return;
        Inventory.Restore(new[] { new Parcel(h.Product, "jar", 3, h.Jars) });
        _gettingBack = !Inventory.GiveBack();
        _toldNoRoom = _gettingBack;
        if (_gettingBack) Notify(Popups.NoRoom);
    }

    private static bool ThugNear(Vector3 stand) => Il2CppScheduleOne.NPCs.NPCManager.NPCRegistry.ToArray()
        .Any(n => n != null && n.IsConscious && Vector3.Distance(n.transform.position, stand) < 5f && n.TryCast<Il2CppScheduleOne.Cartel.CartelGoon>() != null);
}
