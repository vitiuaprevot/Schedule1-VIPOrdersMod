using System;
using System.Linq;
using UnityEngine;
using VipOrders.Core;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

namespace VipOrders;

/// <summary>Rico, who's after one of the regulars. The host's game runs him; both players can tell him to go, chase him and corner him.</summary>
public sealed partial class VipOrdersMod
{
    private Rival _rival = new();
    private Chase? _chase;
    private readonly Guards _muscle = new();
    private readonly Meetup _corner = new();
    private SharedRival? _turf;
    private string _rivalOver = "", _toldSelling = "", _toldRunning = "";
    private string? _toldRivalOver;
    private int _rivalCash;
    private bool _wantsMuscle, _hasMuscle;
    private float _pitchAt, _runAgainAt, _shoutAt;

    private void ForgetRival()
    {
        _rival = new();
        _chase = null;
        _muscle.Forget();
        _corner.Clear();
        _turf = null;
        _rivalOver = _toldSelling = _toldRunning = "";
        _toldRivalOver = null;
        _rivalCash = 0;
        _wantsMuscle = _hasMuscle = false;
        _pitchAt = _runAgainAt = _shoutAt = 0;
    }

    /// <summary>Regulars who don't order now, for whatever reason.</summary>
    private string[] Away(int now) => _rat.Away(now).Concat(_rival.Away(now)).Distinct().ToArray();

    // Host

    /// <returns>False if it can't be done now.</returns>
    private bool StartRival(bool test, bool muscle = false)
    {
        int now = GameFacts.Now;
        var around = Around(test).OrderBy(_ => _rng.Next()).ToList();
        if (around.Count < 2 || VipContact.Find(around[1]) is not { } teller || VipRival.Me == null) return false;
        if ((test ? TestSpot() : GameFacts.PickSpot(_rng)) is not { } spot || !_rival.Start(around[0], around[1], spot, now, test)) return false;
        _wantsMuscle = muscle;
        _hasMuscle = false;
        LoggerInstance.Msg($"A rival dealer is after {Voices.Get(around[0]).Name}, minute {_rival.State.From} to {_rival.State.Until} (now {now}): {PlaceName(spot)}.");
        teller.TextOnly(Voices.RivalTip(around[1], around[0], PlaceName(spot), test ? null : _rival.State.From / OrderBook.Day == now / OrderBook.Day));
        return true;
    }

    private void RivalTick(int now)
    {
        if (!S1API.Entities.NPC.CustomNpcsReady || VipRival.Me is not { } rico || VipRival.Body is not { } body) return;
        foreach (var id in _rival.CameBack(now)) VipContact.Find(id)?.TextOnly(Voices.CameBack(id));
        if (_pause.On && _chase == null)
        {
            if (_rival.Hold(now)) LoggerInstance.Msg("Orders are paused, so the rival comes back tomorrow.");
        }
        else if (_chase == null && _rival.PassTime(now) is { } taken) RivalKeeps(taken, now);

        bool selling = _rival.Selling(now);
        var spot = _rival.Going ? GameFacts.Spot(_rival.State.Spot) : null;
        if (_chase != null && _rival.Going) { RunTick(body, now); return; }
        var at = spot == null ? default : spot.CustomerStandPoint.position;
        var move = _corner.Next(selling && spot != null ? Voices.RivalName : null, _rival.State.Spot, AnyoneWithin(LeaveDistance, rico.Position), selling ? Vector3.Distance(rico.Position, at) : 0);
        if (move.SendHome != null)
        {
            body.Movement.Stop();
            rico.Movement.SpeedMultiplier = 1f;
            rico.Movement.Warp(VipRival.Home);
        }
        if (!selling || spot == null) { if (_muscle.Count > 0) _muscle.Leave(); _hasMuscle = false; return; }
        if (move.Bring)
        {
            Hideouts.Wake(body);
            body.Movement.Stop(); // he may still be running from the last time
            rico.Movement.SpeedMultiplier = 1f;
            rico.Movement.Warp(at);
            LoggerInstance.Msg($"The rival is selling at {at:F1}.");
        }
        else if (!body.IsConscious) { ScaredOff(now); return; } // no need to talk
        if (!_hasMuscle)
        {
            _hasMuscle = true;
            if (_wantsMuscle || GamePlayer.PlayerList.Count > 1) _muscle.Place(at, 1, 3f, 5f);
        }
        _muscle.Patrol(at);
        if (Time.time < _pitchAt || !AnyoneWithin(25f, at)) return;
        _pitchAt = Time.time + _rng.Next(6, 11);
        var near = Players().OrderBy(p => Vector3.Distance(p.transform.position, at)).First().transform.position;
        rico.Movement.FacePoint(near);
    }

    private static GamePlayer[] Players() => GamePlayer.PlayerList.ToArray().Where(p => p != null).ToArray();
    private static bool IsDown(GamePlayer p) => p.IsArrested || p.IsUnconscious || !p.Health.IsAlive;

    /// <summary>Either player told him to go.</summary>
    private void StartChase()
    {
        int now = GameFacts.Now;
        if (_chase != null || _pause.On || !_rival.Selling(now) || VipRival.Me is not { } rico || !AnyoneWithin(12f, rico.Position)) return;
        LoggerInstance.Msg("The rival makes a run for it.");
        _chase = new Chase();
        _runAgainAt = 0;
        if (VipRival.Body is { } legs) rico.Movement.SpeedMultiplier = RivalSpeed / legs.Movement.DefaultWalkSpeed;
        _muscle.Attack(Players().Where(p => !IsDown(p) && Vector3.Distance(p.transform.position, rico.Position) < 40f).ToArray());
        Publish();
    }

    // In metres a second: faster than a player walks, slower than one who sprints.
    private const float RivalSpeed = 5f;

    private void RunTick(Il2CppScheduleOne.NPCs.NPC body, int now)
    {
        var up = Players().Where(p => !IsDown(p)).Select(p => p.transform.position).ToList();
        switch (_chase!.Tick(0.5, up.Select(p => Vector3.Distance(p, body.transform.position)).ToList(), !body.IsConscious))
        {
            case Flight.Caught: ScaredOff(now); return;
            case Flight.GotAway: GotAway(now); return;
        }
        if (Time.time < _runAgainAt && body.Movement.IsMoving) return;
        _runAgainAt = Time.time + 1.6f;
        VipRival.Run(body, up, _rng);
    }

    private void ScaredOff(int now)
    {
        bool test = _rival.Test;
        var id = _rival.State.Id;
        if (_rival.Scare(now) is not { } customer) return;
        LoggerInstance.Msg("The rival gave up.");
        _rivalCash = 150 + 100 * _book.Progress.Level;
        _rivalOver = $"{id}:scared:{customer}";
        ChaseOver();
        VipContact.Find(customer)?.TextOnly(Voices.RivalLeft(customer));
        if (!test) { _trust.Served(customer); Anger(Grudge.Rico); }
        Publish();
    }

    private void GotAway(int now)
    {
        var (id, customer) = (_rival.State.Id, _rival.Customer!);
        if (_rival.Slip(now))
        {
            LoggerInstance.Msg("The rival got away. He'll be back tomorrow.");
            _rivalOver = $"{id}:slipped:{customer}";
        }
        else RivalKeeps(customer, now, id);
        ChaseOver();
        Publish();
    }

    private void RivalKeeps(string customer, int now, string id = "-")
    {
        LoggerInstance.Msg($"The rival took {Voices.Get(customer).Name}.");
        _rivalOver = $"{id}{now}:lost:{customer}";
        VipContact.Find(customer)?.TextOnly(Voices.RivalWon(customer));
    }

    /// <summary>He keeps going until nobody can see him.</summary>
    private void ChaseOver()
    {
        bool ran = _chase != null;
        _chase = null;
        _muscle.Leave();
        _hasMuscle = false;
        if (ran && VipRival.Body is { IsConscious: true } body) VipRival.Run(body, Players().Select(p => p.transform.position).ToList(), _rng);
    }

    /// <summary>For the test keys.</summary>
    private void DropTestRival()
    {
        if (!_rival.Test) return;
        _rival.EndTest();
        ChaseOver();
    }

    // Either player

    private void ThreatenRival()
    {
        if (IsHost) { StartChase(); return; }
        _link.MyReply = Wire.Write(new OfferReply($"rico#{Guid.NewGuid():N}", Word.Threaten));
        _replyUntil = Time.unscaledTime + 10f;
    }

    /// <summary>Tells this player what's new about him.</summary>
    private void RivalNews()
    {
        _turf = IsHost ? SharedRival.Of(_rival, _chase != null, _rivalOver, _rivalCash) : Wire.ReadRival(_link.Rival);
        if (_turf is not { } r || Time.unscaledTime < _readyAt + 5f) return;
        bool selling = r.Selling(GameFacts.Now) && !r.Running;
        VipRival.SetTalk(selling);
        var rico = VipRival.Me;
        float metres = rico == null ? 999f : Vector3.Distance(PlayerPosition, rico.Position);
        if (selling && metres < 45f && _toldSelling != r.Id + r.From) { _toldSelling = r.Id + r.From; Notify(Popups.RivalSelling); }
        if (r.Running && _toldRunning != r.Id + r.From)
        {
            _toldRunning = r.Id + r.From;
            _shoutAt = 0;
            Notify(Popups.RivalRuns);
            if (GamePlayer.PlayerList.Count > 1) Notify(Popups.RivalGuard);
        }
        if ((selling || r.Running) && metres < 30f && Time.unscaledTime > _shoutAt)
        {
            _shoutAt = Time.unscaledTime + (selling ? 9f : 3.5f);
            // Only the host knows how close he is to giving up.
            VipRival.Say(selling ? Voices.RivalPitch(_rng) : Voices.RivalRuns(_chase?.Nerve ?? (metres < 5f ? 0.5 : 1), _rng));
        }
        if (_toldRivalOver == null) { _toldRivalOver = r.Over; return; }
        if (r.Over == _toldRivalOver) return;
        _toldRivalOver = r.Over;
        var parts = r.Over.Split(':');
        if (parts.Length != 3) return;
        switch (parts[1])
        {
            case "scared":
                VipRival.Say(Voices.RivalGivesUp, 5f);
                Notify(Popups.RivalScared(r.Cash));
                Inventory.Pay(r.Cash);
                break;
            case "slipped":
                VipRival.Say(Voices.RivalLaughs, 5f);
                Notify(Popups.RivalSlipped);
                break;
            case "lost": Notify(Popups.RivalLost(Voices.Get(parts[2]).Name)); break;
        }
    }
}
