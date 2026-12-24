using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>A door someone could go in by.</summary>
/// <param name="Metres">How far it is for them.</param>
/// <param name="FromPlayer">How far the nearest player is from it.</param>
public readonly record struct WayIn(int Id, float Metres, float FromPlayer);

public enum GoStep { Wait, Walk, GetUp, Enter }

/// <summary>Nobody stands around with nothing to do. Like the game's own people, they walk to a building and stay in it until they're needed.</summary>
public static class GoingIn
{
    private const float AtDoor = 2f, GetsUpAfter = 20f, LongEnough = 90f;

    /// <summary>The nearest doors first, but not one they'd have to pass a player for.</summary>
    public static IEnumerable<WayIn> Best(IEnumerable<WayIn> doors) => doors.OrderBy(d => d.Metres + (d.FromPlayer < d.Metres ? 40f : 0f));

    /// <param name="idle">Seconds since they were last needed.</param>
    /// <param name="seen">A player's close enough to see them.</param>
    /// <param name="busy">Fighting, running away or talking.</param>
    /// <param name="metres">To the door they're walking to.</param>
    public static GoStep Next(float idle, bool seen, bool down, bool busy, float metres)
    {
        if (!seen) return GoStep.Enter;
        if (down) return idle > GetsUpAfter ? GoStep.GetUp : GoStep.Wait;
        if (idle > LongEnough) return GoStep.Enter;
        if (busy) return GoStep.Wait;
        return metres < AtDoor ? GoStep.Enter : GoStep.Walk;
    }
}
