using VipOrders.Core;

int failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {name}"); if (!ok) failed++; }

OrderBook Open(bool cop) { var b = new OrderBook(); b.Offer(new Order("o1", 5, 500, cop)); b.Accept("o1"); return b; }
HandoverRequest Ask(string id, string who = "A", int units = 5, string order = "o1") => new(id, order, who, units);

var real = Open(false);
var first = real.HandOver(Ask("r1", "A"));
var second = real.HandOver(Ask("r2", "B"));
Check("a real client pays the full price", first is { Outcome: Outcome.Paid, Pay: 500, Units: 5, Seller: "A" });
Check("both hand over at once: only the first is paid", second is { Outcome: Outcome.Refused, Pay: 0, Units: 0 });
Check("the same request twice gets the same answer", real.HandOver(Ask("r1", "A")) == first);

var cop = Open(true);
Check("a cop takes the product and pays nothing", cop.HandOver(Ask("r1")) is { Outcome: Outcome.Busted, Pay: 0, Units: 5 });
Check("a busted order is over", cop.HandOver(Ask("r2")).Outcome == Outcome.Refused);

var picky = Open(false);
Check("wrong amount is refused", picky.HandOver(Ask("r1", units: 4)).Outcome == Outcome.Refused);
Check("and can be tried again", picky.HandOver(Ask("r2")).Outcome == Outcome.Paid);
Check("an old order's id is refused", Open(false).HandOver(Ask("r1", order: "old")).Outcome == Outcome.Refused);

var fresh = new OrderBook();
fresh.Offer(new Order("o1", 5, 500, false));
Check("can't hand over before accepting", fresh.HandOver(Ask("r1")).Outcome == Outcome.Refused);
Check("one order at a time", !fresh.Offer(new Order("o2", 5, 500, false)));
Check("passing ends it", fresh.Pass("o1") && !fresh.Accept("o1") && fresh.Offer(new Order("o3", 5, 500, false)));
fresh.Clear();
Check("clearing forgets everything", fresh.Current == null && fresh.Stage == Stage.None);

int Units(List<Stack>? p) => p?.Sum(s => s.UnitsEach * s.Count) ?? -1;
Check("picks a jar over baggies", Packages.Pick(new[] { new Stack(0, 1, 9), new Stack(1, 5, 1) }, 5) is [{ Slot: 1, Count: 1 }]);
Check("mixes sizes", Units(Packages.Pick(new[] { new Stack(0, 1, 2), new Stack(1, 5, 1) }, 7)) == 7);
Check("won't split a jar", Packages.Pick(new[] { new Stack(0, 5, 3) }, 7) == null);
Check("not enough gives nothing", Packages.Pick(new[] { new Stack(0, 1, 4) }, 5) == null);

var rng = new Random(1); bool same = true;
for (int i = 0; i < 3000; i++)
{
    var sizes = new[] { 1, 5, 20, 3 };
    var stacks = Enumerable.Range(0, rng.Next(1, 5)).Select(s => new Stack(s, sizes[rng.Next(4)], rng.Next(1, 5))).ToArray();
    int need = rng.Next(1, 31);
    var sums = new HashSet<int> { 0 };
    foreach (var s in stacks) sums = sums.SelectMany(t => Enumerable.Range(0, s.Count + 1).Select(n => t + n * s.UnitsEach)).ToHashSet();
    var got = Packages.Pick(stacks, need);
    bool valid = got == null || (Units(got) == need && got.Select(g => g.Slot).Distinct().Count() == got.Count && got.All(g => g.Count <= stacks[g.Slot].Count));
    if (!valid || (got != null) != sums.Contains(need)) { same = false; break; }
}
Check("3000 random inventories match brute force", same);

var shared = new SharedOrder("o1", Stage.Open, 5, 500);
Check("messages survive the trip", Wire.ReadOrder(Wire.Write(shared)) == shared && Wire.ReadRequest(Wire.Write(Ask("r1"))) == Ask("r1") && Wire.ReadResult(Wire.Write(first)) == first);
Check("junk messages are ignored", Wire.ReadOrder("") == null && Wire.ReadOrder("a|9|1|1") == null && Wire.ReadRequest("x") == null && Wire.ReadResult(null) == null);

Console.WriteLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
return failed;
