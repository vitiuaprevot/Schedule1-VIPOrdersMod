using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.Cartel;
using Il2CppScheduleOne.Combat;
using Il2CppScheduleOne.PlayerScripts;
using UnityEngine;
using UnityEngine.AI;
using VipOrders.Core;

namespace VipOrders;

/// <summary>Some of the game's own thugs, walking around a place. Only the host controls them; the game shows them to both players.</summary>
internal sealed class Guards
{
    private sealed class Guard
    {
        public CartelGoon Goon = null!;
        public List<Vector3> Posts = new();
        public int At;
        public float MoveAt, TurnAt, ChaseAt;
        public Vector3 Look;
    }

    private readonly List<Guard> _all = new();
    private readonly System.Random _rng = new();
    private float _placedAt;

    private static bool Up(Guard g) => g.Goon != null && g.Goon.IsConscious;

    public int Count => _all.Count;
    public int Awake => _all.Count(Up);
    /// <summary>One of them is fighting or was knocked out.</summary>
    public bool Fight => _all.Any(g => !Up(g) || g.Goon.Behaviour.CombatBehaviour.Active);
    public Transform? Nearest(Vector3 point) => _all.Where(Up).OrderBy(g => Vector3.Distance(g.Goon.transform.position, point)).FirstOrDefault()?.Goon.transform;

    /// <summary>How far the nearest one who's still standing is.</summary>
    public float Metres(Vector3 point) => Nearest(point) is { } goon ? Vector3.Distance(goon.position, point) : 999f;

    /// <summary>Puts them around a place. Fewer if there isn't room or the game has none free.</summary>
    public int Place(Vector3 middle, int count, float from, float to)
    {
        var pool = Cartel.Instance == null ? null : Cartel.Instance.GoonPool;
        for (int i = 0; i < count && pool != null && pool.UnspawnedGoonCount > 0; i++)
        {
            var posts = Posts(middle, from, to, 360f / count * i);
            if (posts.Count < 3) posts = Posts(middle, from - 1f, to * 1.5f, 360f / count * i); // a tight place
            if (posts.Count == 0) break;
            var goon = pool.SpawnGoon(posts[0]);
            if (goon == null) break;
            Hideouts.Wake(goon); // the pool may hold one who was knocked out earlier
            _all.Add(new Guard { Goon = goon, Posts = posts, Look = Out(middle, posts[0]), MoveAt = Time.time + 3f + 2f * i });
        }
        _placedAt = Time.time;
        return _all.Count;
    }

    private List<Vector3> Posts(Vector3 middle, float from, float to, float start)
    {
        var posts = new List<Vector3>();
        for (int step = 0; step < 24 && posts.Count < 4; step++)
        {
            var want = middle + Quaternion.Euler(0, start + step * 50 + _rng.Next(20), 0) * Vector3.forward * (from + (float)_rng.NextDouble() * (to - from));
            if (NavMesh.SamplePosition(want, out var hit, 1.5f, NavMesh.AllAreas) && System.Math.Abs(hit.position.y - middle.y) < 2f && Hideouts.HasRoom(hit.position)
                && Vector3.Distance(hit.position, middle) >= from - 1f && posts.All(p => Vector3.Distance(p, hit.position) > 2.5f) && _all.All(g => Vector3.Distance(g.Posts[0], hit.position) > 1.5f) && Walkable(middle, hit.position)) posts.Add(hit.position);
        }
        return posts;
    }

    private static bool Walkable(Vector3 from, Vector3 to)
    {
        var path = new NavMeshPath();
        if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
        // Not over a fence and all the way around.
        float length = 0;
        for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
        return length <= Vector3.Distance(from, to) * 1.4f + 1f;
    }

    private static Vector3 Out(Vector3 middle, Vector3 post) => post + (post - middle).normalized * 5f;

    /// <summary>Call often. They walk from place to place, and look around at each.</summary>
    public void Patrol(Vector3 middle)
    {
        foreach (var g in _all.Where(Up))
        {
            Robber.Routine(g.Goon, false);
            var here = g.Goon.transform.position;
            // Leaving a building can put them back at its door, so they may need placing again at first.
            if (Time.time - _placedAt < 5f && Vector3.Distance(here, g.Posts[0]) > 12f) { g.Goon.Movement.Warp(g.Posts[0]); continue; }
            var post = g.Posts[g.At];
            if (Vector3.Distance(here, post) > 1.6f)
            {
                if (!g.Goon.Movement.IsMoving) g.Goon.Movement.SetDestination(post);
                g.MoveAt = Time.time + _rng.Next(4, 8);
                g.TurnAt = 0;
                continue;
            }
            if (Time.time > g.MoveAt && g.Posts.Count > 1) { g.At = (g.At + 1) % g.Posts.Count; continue; }
            if (Time.time > g.TurnAt)
            {
                // Mostly outwards, now and then back at what they're guarding.
                g.Look = _rng.Next(4) == 0 ? middle : here + Quaternion.Euler(0, _rng.Next(-60, 61), 0) * (Out(middle, post) - here);
                g.TurnAt = Time.time + 2.5f;
            }
            g.Goon.Movement.FacePoint(g.Look, 0.5f);
        }
    }

    /// <summary>Whether one of them would notice this player.</summary>
    public bool Notice(Player player)
    {
        var body = player.transform.position;
        foreach (var g in _all.Where(Up))
        {
            var goon = g.Goon.transform;
            var way = Vector3.ProjectOnPlane(body - goon.position, Vector3.up);
            if (BreakIn.Sees(Vector3.Distance(body, goon.position), Vector3.Angle(goon.forward, way), player.Crouched)
                && Hideouts.Sees(goon.position + Vector3.up * 1.6f, body + Vector3.up * (player.Crouched ? 0.6f : 1.2f))) return true;
        }
        return false;
    }

    /// <summary>Call often. Each goes for whoever's nearest.</summary>
    public void Attack(IReadOnlyCollection<Player> players)
    {
        foreach (var g in _all.Where(Up))
        {
            if (Time.time < g.ChaseAt && g.Goon.Behaviour.CombatBehaviour.Active) continue;
            if (Time.time < g.ChaseAt - 2f) continue;
            if (players.OrderBy(p => Vector3.Distance(p.transform.position, g.Goon.transform.position)).FirstOrDefault() is not { } target) continue;
            g.ChaseAt = Time.time + 5f;
            g.Goon.AttackEntity(target.Cast<ICombatTargetable>(), false);
        }
    }

    public void CalmDown()
    {
        foreach (var g in _all.Where(Up))
            if (g.Goon.Behaviour.CombatBehaviour.Active) g.Goon.Behaviour.CombatBehaviour.Disable_Networked(null);
    }

    /// <summary>They go once nobody's close enough to see it.</summary>
    public void Leave(Vector3? from = null)
    {
        foreach (var g in _all) if (g.Goon != null) Robber.SendOff(g.Goon, from);
        _all.Clear();
    }

    /// <summary>For leaving a game, when they're already gone.</summary>
    public void Forget() => _all.Clear();
}
