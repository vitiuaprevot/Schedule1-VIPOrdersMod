using System.Collections.Generic;
using System.Linq;

namespace VipOrders.Core;

/// <summary>What an officer is doing. Best to borrow first; Busy is chasing, searching or driving.</summary>
public enum Duty { None, Patrol, Guard, Checkpoint, Busy }

public readonly record struct Cop(int Id, Duty Duty, bool Awake, float FromPlayer);

/// <summary>Which officers can leave what they're doing when the station has nobody to spare.</summary>
public static class Borrowing
{
    private const float Unseen = 40f;

    public static List<int> Choose(IEnumerable<Cop> officers, int count) =>
        officers.Where(o => o.Awake && o.Duty != Duty.Busy && o.FromPlayer >= Unseen).OrderBy(o => o.Duty).Take(count).Select(o => o.Id).ToList();
}
