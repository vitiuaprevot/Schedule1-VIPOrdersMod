using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>What the crew can make right now. Products, ingredients and effects are the game's ids.</summary>
public interface IKitchen
{
    IReadOnlyList<string> Products { get; }
    IReadOnlyList<string> Ingredients { get; }
    IReadOnlyList<string> Start(string product);
    IReadOnlyList<string> Mix(string product, IReadOnlyList<string> effects, string ingredient);
    float Value(string product, IReadOnlyList<string> effects);
}

/// <summary>What the client asks for, plus one mix that is known to work.</summary>
public sealed record Recipe(string[] Wanted, string[] Banned, int Amount, int Pay, int Days, string Product, string[] Ingredients);

public static class OrderMaker
{
    private const int Tries = 200, MaxIngredients = 5;

    /// <summary>An order the crew can definitely make, easier than <paramref name="level"/> if it has to be, or null.</summary>
    public static Recipe? Make(IKitchen kitchen, Level level, Random rng)
    {
        if (kitchen.Products.Count == 0) return null;
        var known = kitchen.Products.SelectMany(kitchen.Start).ToHashSet();
        for (int number = level.Number; number >= 1; number--)
            if (Try(kitchen, Levels.Get(number), rng, known) is { } recipe) return recipe;
        return null;
    }

    private static Recipe? Try(IKitchen kitchen, Level level, Random rng, HashSet<string> known)
    {
        for (int i = 0; i < Tries; i++)
        {
            var product = kitchen.Products[rng.Next(kitchen.Products.Count)];
            var ingredients = new string[kitchen.Ingredients.Count == 0 ? 0 : rng.Next(1, MaxIngredients + 1)];
            var effects = kitchen.Start(product);
            for (int n = 0; n < ingredients.Length; n++)
            {
                ingredients[n] = kitchen.Ingredients[rng.Next(kitchen.Ingredients.Count)];
                effects = kitchen.Mix(product, effects, ingredients[n]);
                known.UnionWith(effects);
            }
            if (effects.Distinct().Count() < level.Wanted) continue;
            var wanted = Some(effects, level.Wanted, rng);
            var banned = Some(known.Except(effects), level.Banned, rng);
            return new Recipe(wanted, banned, level.Amount, Pay(kitchen, product, effects, level), level.Days, product, ingredients);
        }
        return null;
    }

    /// <summary>A level 1 order for one effect that a product already has without mixing, or null.</summary>
    public static Recipe? Easy(IKitchen kitchen, string effect)
    {
        var level = Levels.Get(1);
        var product = kitchen.Products.FirstOrDefault(p => kitchen.Start(p).Contains(effect));
        return product == null ? null : new Recipe(new[] { effect }, Array.Empty<string>(), level.Amount,
            Pay(kitchen, product, kitchen.Start(product), level), level.Days, product, Array.Empty<string>());
    }

    /// <summary>One client's share of a two-person job. An odd amount rounds up, and so does its price.</summary>
    public static Recipe Halve(Recipe whole) => Share(whole, (whole.Amount + 1) / 2);

    /// <summary>The same order for fewer units, at the same price each.</summary>
    public static Recipe Share(Recipe whole, int amount) =>
        whole with { Amount = amount, Pay = Math.Max(10, (int)Math.Round(whole.Pay * (double)amount / whole.Amount / 10) * 10) };

    /// <summary>The same order by midnight tomorrow, for half as much again.</summary>
    public static Recipe Rush(Recipe plain) => plain with { Days = 1, Pay = (int)Math.Round(plain.Pay * 0.15) * 10 };

    private static int Pay(IKitchen kitchen, string product, IReadOnlyList<string> effects, Level level) =>
        Math.Max(10, (int)Math.Round(kitchen.Value(product, effects) * level.Amount * level.Pay / 10) * 10);

    private static string[] Some(IEnumerable<string> from, int count, Random rng) =>
        from.Distinct().OrderBy(_ => rng.Next()).Take(count).ToArray();
}
