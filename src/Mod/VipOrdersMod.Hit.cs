using System.Linq;
using Il2CppScheduleOne.AvatarFramework.Equipping;
using UnityEngine;
using VipOrders.Core;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

namespace VipOrders;

/// <summary>A hitman after one of the players. The host's game runs him. With two players, only the one he isn't after gets the warning.</summary>
public sealed partial class VipOrdersMod
{
    private const string Knife = "Avatar/Equippables/Knife";

    private Hit _hit = new();
    private Hunt? _hunt;
    private GamePlayer? _prey;
    private SharedHit? _danger;
    private string _hitTeller = "", _hitOver = "", _toldHit = "", _toldFound = "", _toldStrike = "";
    private string? _toldHitOver;
    private Hurt? _hurt;
    private string _nearlyOut = "";
    private int _hitCash;
    private bool _hitFriend, _hitmanOut;
    private float _hitPlaceAt, _hitChaseAt;

    private void ForgetHit()
    {
        _hit = new();
        _hunt = null;
        _prey = null;
        _danger = null;
        _hitTeller = _hitOver = _toldHit = _toldFound = _toldStrike = "";
        _toldHitOver = null;
        _hurt = null;
        _nearlyOut = "";
        _hitCash = 0;
        _hitFriend = false;
        _hitmanOut = true;
        _hitPlaceAt = _hitChaseAt = 0;
    }

    // Host

    /// <summary>The crew did something someone won't forget.</summary>
    private void Anger(Grudge why, string by = "")
    {
        if (_hit.Anger(_rng, GameFacts.Now, why, by)) Hideouts.Log($"Someone's sending a hitman ({why}), minute {_hit.State.From}.");
    }

    /// <summary>For the test keys: one comes right now.</summary>
    private void StartHit(bool friend)
    {
        if (!MakeRoom()) return;
        if (friend && GamePlayer.PlayerList.Count < 2) { Notify(Popups.HitNoFriend); return; }
        Hideouts.Tell = true;
        _hitFriend = friend;
        _hitPlaceAt = 0;
        _hit.StartTest(_rng, GameFacts.Now);
        Notify(Popups.HitSoon);
    }

    private void DropTestHit()
    {
        if (!_hit.Test) return;
        CalmHitman();
        _hunt = null;
        _prey = null;
        _hit.EndTest();
    }

    private bool KnockOutHitman()
    {
        if (_hunt == null || VipHitman.Find(_hit.State.Look)?.Body is not { IsConscious: true } body) return false;
        body.Health.KnockOut();
        return true;
    }

    private void HitTick(int now)
    {
        if (!S1API.Entities.NPC.CustomNpcsReady) return;
        if (_hunt == null)
        {
            if (_hitmanOut) _hitmanOut = !VipHitman.SendHome();
            if (!_pause.On && _hit.PassTime(now)) { Hideouts.Log("The hitman didn't make it this evening."); return; }
            if (_hit.Due(now)) SendHitman();
            return;
        }
        if (VipHitman.Find(_hit.State.Look) is not { Body: { } body } hitman || _prey == null) { HitOver("gone", now); return; }
        var target = _prey.transform.position;
        float metres = Vector3.Distance(body.transform.position, target);
        switch (_hunt.Tick(0.5, metres, VipTail.IsHome(target) || _prey.CurrentVehicle != null, !body.IsConscious, IsDown(_prey), _nearlyOut == _hit.State.Id || _link.Hurts.Contains(_hit.State.Id)))
        {
            case HuntStep.Beaten: HitOver("beaten", now); return;
            case HuntStep.Won: HitOver("won", now); return;
            case HuntStep.Robbed: HitOver("robbed", now); return;
            case HuntStep.GaveUp: HitOver("gone", now); return;
            case HuntStep.Strike:
                Hideouts.Log($"The hitman strikes from {metres:F0} m{(_hunt.Found ? ", without a knife" : "")}.");
                Publish();
                break;
            case HuntStep.Lost:
                if (!AnyoneWithin(35f, body.transform.position)) PlaceHitman(body, target);
                return;
        }
        if (_hunt.Fighting) { Fight(hitman, body); return; }
        if (Hunt.Step(metres) == Pace.Closer)
        {
            hitman.Movement.SpeedMultiplier = metres > 30f ? 2.2f : metres > 18f ? 1.4f : 1f;
            body.Movement.SetDestination(target);
        }
        else body.Movement.Stop();
    }

    private void SendHitman()
    {
        if (Time.time < _hitPlaceAt || _pause.On || S1API.GameTime.TimeManager.SleepInProgress || Robber.Fighting || _chase != null || _breakIn != null || _party.Open(GameFacts.Now)) return;
        _hitPlaceAt = Time.time + 5f;
        var prey = Players().Where(p => !IsDown(p) && p.CurrentVehicle == null && !VipTail.IsHome(p.transform.position) && (!_hit.Test || p == GamePlayer.Local != _hitFriend)).OrderBy(_ => _rng.Next()).FirstOrDefault();
        var away = Away(GameFacts.Now);
        var tellers = Voices.Regulars.Where(v => v.Id != _hit.State.By && !away.Contains(v.Id)).ToList();
        if (prey == null || tellers.Count == 0 || VipHitman.Find(_hit.State.Look)?.Body is not { } body) return;
        Hideouts.Wake(body);
        if (!PlaceHitman(body, prey.transform.position)) return;
        _prey = prey;
        _hunt = new Hunt();
        _hitmanOut = true;
        _hitChaseAt = 0;
        _hitTeller = tellers[_rng.Next(tellers.Count)].Id;
        Hideouts.Log($"A hitman is after a player ({_hit.State.Why}, look {_hit.State.Look}).");
        Publish();
    }

    private bool PlaceHitman(Il2CppScheduleOne.NPCs.NPC body, Vector3 target)
    {
        var place = Hideouts.Find(body, target, 1, _rng).FirstOrDefault();
        if (place.FromClient == 0) return false;
        body.Movement.Stop();
        body.Movement.Warp(new Vector3(place.X, place.Y, place.Z));
        return true;
    }

    private void Fight(VipHitman hitman, Il2CppScheduleOne.NPCs.NPC body)
    {
        var combat = body.Behaviour.CombatBehaviour;
        if (Time.time < _hitChaseAt || _hitChaseAt > 0 && combat.Active) return;
        hitman.Movement.SpeedMultiplier = 1f;
        _hitChaseAt = Time.time + 3f;
        combat.SetDefaultWeapon(_hunt!.Found ? null : Resources.Load<GameObject>(Knife)?.GetComponent<AvatarWeapon>());
        combat.SetTargetAndEnable_Server(_prey!.NetworkObject);
    }

    private void CalmHitman()
    {
        if (_hunt == null || VipHitman.Find(_hit.State.Look)?.Body is not { } body) return;
        if (body.Behaviour.CombatBehaviour.Active) body.Behaviour.CombatBehaviour.Disable_Networked(null);
        if (body.IsConscious) VipRival.Run(body, Players().Select(p => p.transform.position).ToList(), _rng);
    }

    private void HitOver(string how, int now)
    {
        LoggerInstance.Msg($"The hitman: {how}.");
        CalmHitman();
        _hitOver = $"{_hit.State.Id}:{how}:{(_prey == null ? "" : _prey.PlayerCode)}";
        _hitCash = 300 + 100 * _book.Progress.Level;
        if (how is not ("won" or "robbed")) VipContact.Find(_hitTeller)?.TextOnly(how == "beaten" ? Voices.HitBeaten(_hitTeller) : Voices.HitGone(_hitTeller));
        _hunt = null;
        _prey = null;
        _hit.Finish(now);
        Publish();
    }

    /// <summary>Someone was pointed out. If it's him, he can't sneak up any more.</summary>
    private void CheckHitman(CallOut call)
    {
        if (_hunt == null || VipHitman.Find(_hit.State.Look) is not { } hitman || Vector3.Distance(hitman.Position, new Vector3(call.X, call.Y, call.Z)) > 5f || !_hunt.CallOut()) return;
        LoggerInstance.Msg("Someone spotted the hitman.");
        Publish();
    }

    private SharedHit HitNow() => SharedHit.Of(_hit, _hitTeller, _prey == null ? "" : _prey.PlayerCode, _hunt, _hitOver, _hitCash);

    // Either player

    private void HitNews()
    {
        _danger = IsHost ? HitNow() : Wire.ReadHit(_link.Hit);
        if (_danger is not { } h || Time.unscaledTime < _readyAt + 5f) return;
        var me = GamePlayer.Local.PlayerCode;
        bool mine = h.Target == me;
        if (h.Tells(me, GamePlayer.PlayerList.Count) && !h.Fighting && _toldHit != h.Id && VipContact.Find(h.Teller) is { } teller)
        {
            if (teller.TextHere(Voices.HitWarning(h.Teller, h.Why, h.Look, mine, Settings.CallOutKey.ToString(), h.By))) _toldHit = h.Id;
        }
        if (h.Found && _toldFound != h.Id) { _toldFound = h.Id; Notify(Popups.HitFound); }
        if (h.Fighting && _toldStrike != h.Id) { _toldStrike = h.Id; Notify(mine ? Popups.HitStrikes : Popups.HitStrikesFriend); }
        if (!mine || !h.Fighting) _hurt = null;
        else if ((_hurt ??= new Hurt()).NearlyOut(GamePlayer.Local.Health.CurrentHealth))
        {
            if (IsHost) _nearlyOut = h.Id;
            else _link.MyHurt = h.Id;
        }
        if (_toldHitOver == null) { _toldHitOver = h.Over; return; }
        if (h.Over == _toldHitOver) return;
        _toldHitOver = h.Over;
        var parts = h.Over.Split(':');
        if (parts.Length != 3) return;
        switch (parts[1])
        {
            case "beaten":
                Notify(Popups.HitBeaten(h.Cash));
                Inventory.Pay(h.Cash);
                break;
            case "robbed":
                if (parts[2] != me) { Notify(Popups.HitRobbedFriend); break; }
                int taken = SharedHit.Taken(h.Cash, S1API.Money.Money.GetCashBalance());
                if (taken > 0) Inventory.Pay(-taken);
                Notify(Popups.HitRobbed(taken));
                break;
            case "won": Notify(parts[2] == me ? Popups.HitWon : Popups.HitWonFriend); break;
            default: Notify(Popups.HitGaveUp); break;
        }
    }
}
