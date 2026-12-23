namespace VipOrders.Core;

public enum TailEnd { None, Lost, GaveUp, LedHome }
public enum Pace { Closer, Stay, Back }

/// <summary>Someone following the seller after a deal.</summary>
public sealed class Tail
{
    private const float TooFar = 60f, LosesAfter = 20f, GivesUpAfter = 300f, Farthest = 25f, Nearest = 15f, LearnsAfter = 10f;
    private float _time, _far, _followed;

    /// <param name="atHome">The seller is inside a property the crew owns. Only counts once they've been followed for a bit, so there was a chance to notice.</param>
    public TailEnd Tick(float seconds, float metres, bool atHome)
    {
        _time += seconds;
        _far = metres > TooFar ? _far + seconds : 0;
        if (_far >= LosesAfter) return TailEnd.Lost;
        if (!atHome && metres <= TooFar) _followed += seconds;
        if (atHome && metres <= TooFar && _followed >= LearnsAfter) return TailEnd.LedHome;
        return _time >= GivesUpAfter ? TailEnd.GaveUp : TailEnd.None;
    }

    public static Pace Step(float metres) => metres > Farthest ? Pace.Closer : metres < Nearest ? Pace.Back : Pace.Stay;
}
