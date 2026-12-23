using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>A stack of packages: which slot, units in each package, how many packages.</summary>
public readonly record struct Stack(int Slot, int UnitsEach, int Count);

public static class Packages
{
    /// <summary>Whole packages adding up to exactly <paramref name="need"/>, or null. Never opens or splits a package.</summary>
    public static List<Stack>? Pick(IEnumerable<Stack> stacks, int need)
    {
        if (need <= 0) return null;
        // best[t] = the packages that make up t units, built one stack at a time.
        var best = new List<Stack>?[need + 1];
        best[0] = new List<Stack>();
        foreach (var stack in stacks.Where(s => s.UnitsEach > 0 && s.Count > 0).OrderByDescending(s => s.UnitsEach))
        {
            for (int total = need; total >= stack.UnitsEach; total--)
            {
                if (best[total] != null) continue;
                for (int n = 1; n <= stack.Count && n * stack.UnitsEach <= total; n++)
                {
                    var rest = best[total - n * stack.UnitsEach];
                    if (rest == null) continue;
                    best[total] = new List<Stack>(rest) { stack with { Count = n } };
                    break;
                }
            }
        }
        return best[need];
    }

    /// <summary>How much each guest at a test party wants, so that the host can serve them: two baggies, or one of the smallest package they carry.</summary>
    public static int ForTest(IReadOnlyCollection<int> sizes) => sizes.Count == 0 || sizes.Min() == 1 ? 2 : sizes.Min();
}
