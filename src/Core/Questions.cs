using System;
using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>The one question the crew can ask before accepting. An answer is a hint, never proof.</summary>
public static class Questions
{
    private static readonly string[] Invented = { "Big Tony", "Ricky", "my cousin Sal", "Slim Nate", "a guy called Duke" };

    public static string Ask(bool hasBought) => hasBought ? "What did you get last time?" : "Who sent you?";

    /// <param name="last">What this regular last bought, or null for anyone who hasn't bought yet.</param>
    /// <param name="known">Names of customers the crew really has.</param>
    public static string Answer(Voice voice, Kind kind, string[]? last, IReadOnlyList<string> known, IReadOnlyList<string> effects,
        Func<string, string> effectName, Random rng)
    {
        bool real = kind == Kind.Real;
        bool right = rng.NextDouble() < (real ? 0.85 : 0.35);
        // Real clients get it wrong now and then too, so a wrong answer isn't proof.
        bool guess = rng.NextDouble() < (real ? 0.3 : 0.5);

        string? answer = null;
        if (last is { Length: > 0 })
        {
            var others = effects.Where(e => !last.Contains(e)).ToList();
            if (right) answer = Voices.And(last.Select(effectName), "and");
            else if (guess && others.Count > 0) answer = effectName(others[rng.Next(others.Count)]);
            return Voices.Styled(voice, answer == null ? voice.Dodge : voice.Recall.Replace("{last}", answer));
        }
        if (right && known.Count > 0) answer = known[rng.Next(known.Count)];
        else if (!right && guess) answer = Invented[rng.Next(Invented.Length)];
        return Voices.Styled(voice, answer == null ? Voices.Stranger.Dodge : Voices.Stranger.Recall.Replace("{last}", answer));
    }
}
