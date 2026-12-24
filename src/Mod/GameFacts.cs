using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.Effects;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.Product;
using UnityEngine;
using VipOrders.Core;
using EffectList = Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.Effects.Effect>;
using GameMap = Il2CppScheduleOne.Map.Map;

namespace VipOrders;

/// <summary>What the crew has unlocked, using the game's own mixing and prices. Read only.</summary>
internal sealed class GameFacts : IKitchen
{
    private readonly Dictionary<string, ProductDefinition> _products = new();
    private readonly Dictionary<string, Effect> _ingredients = new();
    private readonly Dictionary<string, Effect> _effects = new();

    public GameFacts()
    {
        foreach (var product in ProductManager.DiscoveredProducts)
            if (product != null) _products[product.ID] = product;
        foreach (var item in ProductManager.Instance.ValidMixIngredients)
            if (item != null && item.IsUnlocked && item.Properties is { Count: > 0 } effects) _ingredients[item.ID] = effects[0];
        Products = _products.Keys.ToList();
        Ingredients = _ingredients.Keys.ToList();
    }

    public IReadOnlyList<string> Products { get; }
    public IReadOnlyList<string> Ingredients { get; }
    public IReadOnlyList<string> Start(string product) => Ids(_products[product].Properties);
    public IReadOnlyList<string> Mix(string product, IReadOnlyList<string> effects, string ingredient) =>
        Ids(EffectMixCalculator.MixProperties(ToGame(effects), _ingredients[ingredient], _products[product].DrugType));
    public float Value(string product, IReadOnlyList<string> effects) =>
        ProductManager.CalculateProductValue(_products[product].BasePrice, ToGame(effects));

    /// <summary>The effect's name on screen. Knows every effect this kitchen has come across.</summary>
    public string EffectName(string id) => _effects.TryGetValue(id, out var effect) ? effect.Name : id;

    private List<string> Ids(EffectList list)
    {
        var ids = new List<string>();
        foreach (var effect in list)
        {
            _effects[effect.ID] = effect;
            ids.Add(effect.ID);
        }
        return ids;
    }

    private EffectList ToGame(IReadOnlyList<string> ids)
    {
        var list = new EffectList();
        foreach (var id in ids) list.Add(_effects[id]);
        return list;
    }

    // Facts that don't depend on what's unlocked

    /// <summary>Total in-game minutes since the save began.</summary>
    public static int Now => TimeManager.Instance.GetTotalMinSum();

    /// <summary>A product's effects, or null if there's no such product.</summary>
    public static IReadOnlyCollection<string>? EffectsOf(string productId)
    {
        foreach (var product in ProductManager.Instance.AllProducts)
        {
            if (product == null || product.ID != productId) continue;
            var ids = new List<string>();
            foreach (var effect in product.Properties) ids.Add(effect.ID);
            return ids;
        }
        return null;
    }

    /// <summary>An effect's name on screen, on either player's game.</summary>
    public static string NameOf(string effectId)
    {
        foreach (var product in ProductManager.Instance.AllProducts)
            if (product != null)
                foreach (var effect in product.Properties)
                    if (effect.ID == effectId) return effect.Name;
        foreach (var item in ProductManager.Instance.ValidMixIngredients)
            if (item != null && item.Properties != null)
                foreach (var effect in item.Properties)
                    if (effect.ID == effectId) return effect.Name;
        return effectId;
    }

    /// <summary>Where something of ours is going on already.</summary>
    public static System.Func<HashSet<string>> Taken { get; set; } = () => new();

    /// <summary>The id of a deal location in an unlocked area: random, or the one nearest to a point.</summary>
    public static string? PickSpot(System.Random rng, Vector3? near = null)
    {
        var spots = Quiet(Spots(true));
        if (spots.Count == 0) return null;
        return (near is { } point
            ? spots.OrderBy(s => Vector3.Distance(s.CustomerStandPoint.position, point)).First()
            : spots[rng.Next(spots.Count)]).StaticGUID;
    }

    /// <summary>Like <see cref="PickSpot"/>, but with room for a crowd.</summary>
    public static string? PickPartySpot(System.Random rng, Vector3? near = null)
    {
        var spots = Quiet(Spots(true).GroupBy(s => s.StaticGUID).Select(g => g.First())).OrderBy(s => near is { } point ? Vector3.Distance(s.CustomerStandPoint.position, point) : rng.Next());
        return spots.FirstOrDefault(s => PartyFloor.At(s.StaticGUID) != null)?.StaticGUID;
    }

    // Somewhere no ordinary customer is due, if there is one, so two people don't stand on the same spot.
    private static List<DeliveryLocation> Quiet(IEnumerable<DeliveryLocation> spots)
    {
        var all = spots.ToList();
        var taken = Taken();
        if (all.Where(s => !taken.Contains(s.StaticGUID)).ToList() is { Count: > 0 } free) all = free;
        var quiet = all.Where(s => s.ScheduledContracts == null || s.ScheduledContracts.Count == 0).ToList();
        return quiet.Count > 0 ? quiet : all;
    }

    /// <summary>Another deal location, one of the five nearest to this one.</summary>
    public static string? PickNext(System.Random rng, string from)
    {
        if (Spot(from) is not { } start) return null;
        var near = Quiet(Spots(true).Where(s => s.StaticGUID != from))
            .OrderBy(s => Vector3.Distance(s.CustomerStandPoint.position, start.CustomerStandPoint.position)).Take(5).ToList();
        return near.Count == 0 ? null : near[rng.Next(near.Count)].StaticGUID;
    }

    /// <summary>A deal location far from this one, for a job's other client, or null.</summary>
    public static string? PickFar(System.Random rng, string from)
    {
        if (Spot(from) is not { } start) return null;
        var far = Quiet(Spots(true).Where(s => Vector3.Distance(s.CustomerStandPoint.position, start.CustomerStandPoint.position) > FarApart));
        return far.Count == 0 ? null : far[rng.Next(far.Count)].StaticGUID;
    }

    private const float FarApart = 80f;

    /// <summary>Names of the customers the crew has.</summary>
    public static List<string> Customers()
    {
        var names = new List<string>();
        foreach (var customer in Customer.UnlockedCustomers)
            if (customer != null && customer.NPC != null) names.Add(customer.NPC.LongDisplayName);
        return names;
    }

    /// <summary>Every effect an ingredient can give.</summary>
    public static List<string> Effects()
    {
        var ids = new HashSet<string>();
        foreach (var item in ProductManager.Instance.ValidMixIngredients)
            if (item != null && item.Properties != null)
                foreach (var effect in item.Properties) ids.Add(effect.ID);
        return ids.ToList();
    }

    public static DeliveryLocation? Spot(string id) => Spots(false).FirstOrDefault(s => s.StaticGUID == id);

    private static IEnumerable<DeliveryLocation> Spots(bool unlockedOnly)
    {
        foreach (var region in GameMap.Instance.Regions)
        {
            if (region == null || region.RegionDeliveryLocations == null || (unlockedOnly && !region.IsUnlocked)) continue;
            foreach (var spot in region.RegionDeliveryLocations)
                if (spot != null && spot.CustomerStandPoint != null && !string.IsNullOrEmpty(spot.StaticGUID)) yield return spot;
        }
    }
}
