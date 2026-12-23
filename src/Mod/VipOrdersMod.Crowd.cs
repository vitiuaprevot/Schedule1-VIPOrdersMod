using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VipOrders.Core;
using GameNpc = Il2CppScheduleOne.NPCs.NPC;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

namespace VipOrders;

/// <summary>What people do at a party: turn up, dance, drink, get bored, run from the police. The host's game moves them, and the game shows it to both players.</summary>
public sealed partial class VipOrdersMod
{
    private const string Beer = "Avatar/Equippables/Beer";
    private const float AfterParty = 45f, RunFor = 12f;

    private enum Doing { Nothing, Dancing, Drinking }
    private enum Whereabouts { Home, Coming, Here, Leaving }

    private sealed class Goer
    {
        public Whereabouts Where;
        public Doing Doing;
        public string Dance = "";
        public float ChangeAt;
        public Vector3 Way; // where they came from or are going
    }

    private readonly Dictionary<string, Goer> _goers = new();
    private PartyFloor? _floor;
    private Hype _hype = new();
    private string _show = "";
    private bool _wentHome;
    private float _showUntil, _runUntil, _nextArrival;

    private void ForgetCrowd()
    {
        _goers.Clear();
        _floor = null;
        _hype = new();
        _show = "";
        _showUntil = _runUntil = _nextArrival = 0;
    }

    private static GameNpc? Body(VipContact? who) => who == null || who.gameObject == null ? null : who.gameObject.GetComponent<GameNpc>();

    private Goer State(string id) => _goers.TryGetValue(id, out var goer) ? goer : _goers[id] = new Goer();

    private bool IsHere(string id) => VipContact.Find(id) is { } who && _places.TryGetValue(id, out var place) && Vector3.Distance(who.Position, place) < 3f;

    /// <summary>Gives everyone their own place. Done once for each party.</summary>
    private void PlanFloor()
    {
        if (_placedFor == _party.Id) return;
        _placedFor = _party.Id;
        _places.Clear();
        _goers.Clear();
        _hype = new Hype(_party.Served);
        _show = _party.State.Spot;
        _showUntil = 0;
        _wentHome = false;
        _floor = PartyFloor.At(_party.State.Spot);
        // The host first, nearest to the middle.
        var guests = _party.State.Guests.Select(g => g.Contact).Where(id => !Party.IsCrowd(id)).OrderBy(id => id != _party.State.Host).ToList();
        if (_floor == null)
        {
            LoggerInstance.Warning("There's no room for a crowd here, so only the guests come.");
            if (GameFacts.Spot(_party.State.Spot)?.CustomerStandPoint is { } stand)
                for (int i = 0; i < guests.Count; i++) _places[guests[i]] = stand.position + stand.right * (0.9f * i);
            return;
        }
        for (int i = 0; i < guests.Count; i++) _places[guests[i]] = _floor.Places[i];
        for (int i = 0; i < Voices.Crowd.Count; i++) _places[Voices.Crowd[i].Id] = _floor.Places[Party.MostGuests + i];
        LoggerInstance.Msg($"The party has room for {_floor.Free.Count} people. The music's at {_floor.Speaker:F1}.");
    }

    /// <summary>Call often. Goes on for a while after the party itself.</summary>
    /// <param name="paused">Nobody can be served now, so nobody gets bored either.</param>
    private void CrowdTick(int now, bool paused)
    {
        bool open = _party.Open(now);
        if (open) PlanFloor();
        if (!open && _showUntil > 0 && Time.time > _showUntil) { _show = ""; _showUntil = 0; LoggerInstance.Msg("The music stopped."); }
        if (_floor == null || !S1API.Entities.NPC.CustomNpcsReady) return;
        if (open && !paused) _hype.Tick(0.5, _party.Up != null);
        if (Time.time < _runUntil) return;

        bool on = _show != "";
        if (!open && !on && !_wentHome) WalkOff();
        int come = on ? Hype.Crowd(_hype.Level, Voices.Crowd.Count) : 0;
        for (int i = 0; i < Voices.Crowd.Count; i++)
        {
            var id = Voices.Crowd[i].Id;
            bool buying = open && _party.State.Guests.Any(g => g.Contact == id && !g.Served);
            Attend(id, i < come || buying);
        }
        Liven(on);
    }

    private void Attend(string id, bool wanted)
    {
        var goer = State(id);
        if (goer.Where == Whereabouts.Home && !wanted || VipContact.Find(id) is not { } who || Body(who) is not { } body) return;
        var place = _places[id];
        if (body.IsConscious) _down.Remove(id); else { if (goer.Where != Whereabouts.Home) { GetUp(who); return; } }
        switch (goer.Where)
        {
            case Whereabouts.Home when Time.time >= _nextArrival:
                Hideouts.Wake(body);
                who.Movement.SpeedMultiplier = 1f;
                if (!AnyoneWithin(40f, _floor!.Middle)) { who.Movement.Warp(place); goer.Where = Whereabouts.Here; break; }
                _nextArrival = Time.time + 2.5f;
                var from = Hideouts.Find(body, _floor.Middle, 1, _rng).FirstOrDefault();
                if (from.FromClient == 0) return; // nowhere to come from without being seen, so later
                goer.Way = new Vector3(from.X, from.Y, from.Z);
                who.Movement.Warp(goer.Way);
                goer.Where = Whereabouts.Coming;
                break;
            case Whereabouts.Coming when !wanted:
            case Whereabouts.Here when !wanted:
                Stop(id);
                if (goer.Way == default && Hideouts.Find(body, _floor!.Middle, 1, _rng).FirstOrDefault() is { FromClient: > 0 } to) goer.Way = new Vector3(to.X, to.Y, to.Z);
                if (goer.Way != default) body.Movement.SetDestination(goer.Way);
                goer.Where = Whereabouts.Leaving;
                break;
            case Whereabouts.Here when Vector3.Distance(who.Position, place) >= 3f: // pushed aside
                goer.Where = Whereabouts.Coming;
                break;
            case Whereabouts.Coming:
                if (Vector3.Distance(who.Position, place) < 1.2f) goer.Where = Whereabouts.Here;
                else if (!body.Movement.IsMoving) body.Movement.SetDestination(place);
                break;
            case Whereabouts.Leaving when wanted && _show != "":
                goer.Where = Whereabouts.Coming;
                break;
            case Whereabouts.Leaving:
                if (!AnyoneWithin(25f, who.Position)) SendHome(id, who);
                else if (goer.Way != default && !body.Movement.IsMoving && Vector3.Distance(who.Position, goer.Way) > 2f) body.Movement.SetDestination(goer.Way);
                break;
        }
    }

    /// <summary>The guests don't stand around once it's over. They're taken home when nobody's near them any more.</summary>
    private void WalkOff()
    {
        _wentHome = true;
        foreach (var id in _places.Keys.Where(id => !Party.IsCrowd(id) && State(id).Where != Whereabouts.Leaving && !(_book.Stage is Stage.Offered or Stage.Open && _book.Current!.Has(id)) && IsHere(id)).ToList())
        {
            if (VipContact.Find(id) is not { } who || Body(who) is not { IsConscious: true } body) continue;
            Stop(id);
            if (Hideouts.Find(body, _floor!.Middle, 1, _rng).FirstOrDefault() is { FromClient: > 0 } to) body.Movement.SetDestination(new Vector3(to.X, to.Y, to.Z));
        }
    }

    private void SendHome(string id, VipContact who)
    {
        Stop(id);
        who.Movement.SpeedMultiplier = 1f;
        who.Movement.Warp(who.Home);
        State(id).Where = Whereabouts.Home;
        State(id).Way = default;
    }

    /// <summary>Everyone who's there and doesn't want their order now dances, drinks or stands around.</summary>
    private void Liven(bool on)
    {
        var here = _places.Keys.Where(id => (!Party.IsCrowd(id) || State(id).Where == Whereabouts.Here) && IsHere(id) && Body(VipContact.Find(id)) is { IsConscious: true }).ToList();
        foreach (var id in _places.Keys.Except(here)) Stop(id);
        if (_party.Up is { } up && here.Remove(up)) { Stop(up); FaceNearest(up); }
        int dancers = on ? _showUntil > 0 ? here.Count : Hype.Dancers(_hype.Level, here.Count) : 0;
        var dancing = here.Where(id => State(id).Doing == Doing.Dancing).ToList();
        // One or two changes at a time, so they don't all start and stop at once.
        if (dancing.Count > dancers) Stop(dancing[_rng.Next(dancing.Count)]);
        foreach (var id in here.Where(id => State(id).Doing != Doing.Dancing).OrderBy(_ => _rng.Next()).Take(Math.Min(2, dancers - dancing.Count))) Dance(id);
        foreach (var id in here.Where(id => State(id).Doing != Doing.Dancing && Time.time > State(id).ChangeAt))
        {
            bool drank = State(id).Doing == Doing.Drinking;
            Stop(id);
            State(id).ChangeAt = Time.time + _rng.Next(5, 11);
            if (!drank && on) Drink(id);
            else VipContact.Find(id)?.Movement.FacePoint(Neighbour(id, here));
        }
    }

    private Vector3 Neighbour(string id, List<string> here) =>
        here.Where(o => o != id).Select(o => _places[o]).OrderBy(p => Vector3.Distance(p, _places[id])).DefaultIfEmpty(_floor!.Middle).First();

    private static void FaceNearest(string id)
    {
        if (VipContact.Find(id) is not { } who) return;
        var near = GamePlayer.PlayerList.ToArray().Where(p => p != null).OrderBy(p => Vector3.Distance(p.transform.position, who.Position)).FirstOrDefault();
        if (near != null && Vector3.Distance(near.transform.position, who.Position) < 20f) who.Movement.FacePoint(near.transform.position);
    }

    private void Dance(string id)
    {
        if (Body(VipContact.Find(id)) is not { } body) return;
        Stop(id);
        var goer = State(id);
        VipContact.Find(id)!.Movement.FacePoint(_floor!.Middle);
        goer.Dance = "IsDancing" + _rng.Next(1, 4);
        goer.Doing = Doing.Dancing;
        body.SetAnimationBool_Networked(null, goer.Dance, true);
    }

    private void Drink(string id)
    {
        if (Body(VipContact.Find(id)) is not { } body) return;
        State(id).Doing = Doing.Drinking;
        body.SetEquippable_Client(null, Beer);
        body.SetAnimationBool_Networked(null, "Drinking", true);
    }

    private void Stop(string id)
    {
        var goer = State(id);
        if (goer.Doing == Doing.Nothing) return;
        if (Body(VipContact.Find(id)) is { } body)
        {
            if (goer.Doing == Doing.Dancing) body.SetAnimationBool_Networked(null, goer.Dance, false);
            else
            {
                body.SetAnimationBool_Networked(null, "Drinking", false);
                body.SetEquippable_Client(null, "");
            }
        }
        goer.Doing = Doing.Nothing;
        goer.ChangeAt = 0;
    }

    /// <summary>The music cuts out and everyone runs, each their own way.</summary>
    private void Scatter()
    {
        _show = "";
        _showUntil = 0;
        if (_floor == null) return;
        _runUntil = Time.time + RunFor;
        int turn = _rng.Next(360), i = 0;
        foreach (var id in _places.Keys)
        {
            if (!IsHere(id) && State(id).Where is not (Whereabouts.Coming or Whereabouts.Leaving) || VipContact.Find(id) is not { } who || Body(who) is not { IsConscious: true } body) continue;
            Stop(id);
            who.Movement.SpeedMultiplier = 2.4f;
            var goer = State(id);
            for (int tries = 0; tries < 8; tries++)
            {
                var want = _floor.Middle + Quaternion.Euler(0, turn + 37 * i++, 0) * Vector3.forward * _rng.Next(28, 45);
                if (!UnityEngine.AI.NavMesh.SamplePosition(want, out var hit, 5f, UnityEngine.AI.NavMesh.AllAreas) || !body.Movement.CanGetTo(hit.position, 1.5f)) continue;
                goer.Way = hit.position;
                body.Movement.SetDestination(hit.position);
                break;
            }
            goer.Where = Whereabouts.Leaving;
        }
    }

    /// <summary>For the test keys: nobody's left from the last party.</summary>
    private void ClearCrowd()
    {
        foreach (var id in _places.Keys.ToList())
        {
            Stop(id);
            if (VipContact.Find(id) is not { } who) continue;
            if (Party.IsCrowd(id) && State(id).Where != Whereabouts.Home) SendHome(id, who);
            who.Movement.SpeedMultiplier = 1f;
        }
        _places.Clear();
        _placedFor = "";
        ForgetCrowd();
    }
}
