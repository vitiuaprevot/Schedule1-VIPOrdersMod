namespace VipOrders.Core;

/// <summary>Orders stop while the players' versions don't match. Someone who's still loading in looks the same at first, so it waits a while.</summary>
public sealed class Pause
{
    private const float Patience = 90f;
    private float? _since;

    public bool On { get; private set; }

    /// <summary>Call often. True once, when the pause starts.</summary>
    public bool Tick(string? problem, float now)
    {
        if (problem == null) { _since = null; On = false; return false; }
        _since ??= now;
        if (On || now - _since < Patience) return false;
        return On = true;
    }
}
