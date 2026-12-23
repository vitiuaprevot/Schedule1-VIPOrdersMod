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
            int pay = Math.Max(10, (int)Math.Round(kitchen.Value(product, effects) * level.Amount * level.Pay / 10) * 10);
            return new Recipe(wanted, banned, level.Amount, pay, level.Days, product, ingredients);
        }
        return null;
    }

    private static string[] Some(IEnumerable<string> from, int count, Random rng) =>
        from.Distinct().OrderBy(_ => rng.Next()).Take(count).ToArray();
}
