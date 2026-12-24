using System.Linq;
using S1API.Entities;
using S1API.Entities.Appearances.AccessoryFields;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Entities.Appearances.FaceLayerFields;
using UnityEngine;
using VipOrders.Core;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

namespace VipOrders;

/// <summary>Someone in ordinary clothes who follows the seller home after some deals. The host's game controls them.</summary>
public sealed class VipTail : NPC
{
    private static readonly Vector3 Home = new(-60f, 1.06f, 70f);

    private static GamePlayer? _seller;
    private static Tail? _tail;
    private static string _client = "";
    private static float _startAt;
    private static bool _away, _test;

    public override bool IsPhysical => true;

    protected override void ConfigurePrefab(NPCPrefabBuilder builder) => builder
        .WithIdentity("vip_orders_tail", "Shady", "guy")
        .WithSpawnPosition(Home)
        .WithAppearanceDefaults(a =>
        {
            a.Gender = 0f;
            a.Height = 1f;
            a.Weight = 0.45f;
            a.HairPath = HairStyle.Balding;
            a.HairColor = new Color(0.25f, 0.18f, 0.12f);
            var skin = new Color32(210, 170, 145, 255);
            a.SkinColor = skin;
            a.LeftEyeLidColor = skin;
            a.RightEyeLidColor = skin;
            a.WithFaceLayer(Face.Neutral, Color.black);
            a.WithBodyLayer(Shirts.TShirt, new Color(0.45f, 0.45f, 0.42f));
            a.WithBodyLayer(Pants.Jeans, new Color(0.3f, 0.3f, 0.32f));
            a.WithAccessoryLayer(Feet.Sneakers, new Color(0.25f, 0.25f, 0.25f));
        });

    protected override void OnCreated()
    {
        base.OnCreated();
        Appearance.Build();
    }

    private static VipTail? Me => All.OfType<VipTail>().LastOrDefault(t => t.gameObject != null);

    /// <summary>They show up a little after the deal, once the seller has started to leave. False if they can't.</summary>
    public static bool Follow(GamePlayer seller, string client, bool test = false)
    {
        if (_startAt > 0 && !(test && _test)) return false; // one at a time
        if (test && IsHome(seller.transform.position)) return false;
        _test = test;
        _seller = seller;
        _client = client;
        _tail = null;
        _startAt = Time.time + 15f;
        return true;
    }

    /// <summary>Makes room for the next test.</summary>
    public static void DropTest()
    {
        if (!_test || _startAt == 0) return;
        if (_away && Me is { } me) me.gameObject.GetComponent<Il2CppScheduleOne.NPCs.NPC>()?.Movement.Stop();
        Stop();
    }

    public static void Forget()
    {
        _seller = null;
        _tail = null;
        _startAt = 0;
        _away = false;
    }

    /// <summary>Call often. Says once how it ended, and whose deal it was. With no end, Test means a test one couldn't start.</summary>
    public static (TailEnd End, string Client, bool Test) Tick(float seconds, System.Random rng)
    {
        if (_seller == null)
        {
            // They left the game. The one following stops, and goes once nobody's near.
            if (_startAt > 0) { if (_away && Me is { } left) left.gameObject.GetComponent<Il2CppScheduleOne.NPCs.NPC>()?.Movement.Stop(); Stop(); }
            GoHome();
            return default;
        }
        if (Time.time < _startAt || !CustomNpcsReady || Me is not { } me) return default;
        var native = me.gameObject.GetComponent<Il2CppScheduleOne.NPCs.NPC>();
        if (native == null) return default;
        var target = _seller.transform.position;
        if (_tail == null)
        {
            if (IsHome(target)) { Stop(); return (TailEnd.None, "", _test); } // already indoors, so there's nobody to follow
            var place = Hideouts.Find(native, target, 1, rng).FirstOrDefault();
            // Nowhere to come from without being seen, so nobody follows this time.
            if (place.FromClient == 0) { Stop(); return (TailEnd.None, "", _test); }
            Hideouts.Wake(native);
            native.Movement.Warp(new Vector3(place.X, place.Y, place.Z));
            _tail = new Tail();
            _away = true;
            Hideouts.Log("The shady guy started following the seller.");
            return default;
        }
        float metres = Vector3.Distance(native.transform.position, target);
        var end = native.IsConscious ? _tail.Tick(seconds, metres, IsHome(target)) : TailEnd.Lost;
        if (end != TailEnd.None)
        {
            native.Movement.Stop();
            Stop();
            Hideouts.Log($"The one following stopped: {end}.");
            return (end, _client, _test);
        }
        if (Tail.Step(metres) == Pace.Closer)
        {
            me.Movement.SpeedMultiplier = metres > 35f ? 2.2f : 1.2f;
            native.Movement.SetDestination(target);
        }
        else native.Movement.Stop();
        return default;
    }

    private static void Stop()
    {
        _seller = null;
        _tail = null;
        _startAt = 0;
    }

    private static void GoHome()
    {
        if (!_away || Me is not { } me || VipOrdersMod.AnyoneWithin(40f, me.Position)) return;
        me.Movement.SpeedMultiplier = 1f;
        me.Movement.Warp(Home);
        _away = false;
    }

    internal static bool IsHome(Vector3 point)
    {
        foreach (var property in Il2CppScheduleOne.Property.Property.OwnedProperties)
            if (property != null && property.DoBoundsContainPoint(point)) return true;
        return false;
    }
}
