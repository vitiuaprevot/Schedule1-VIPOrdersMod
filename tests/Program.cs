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

// Levels

Check("the level table", Levels.Get(4) == new Level(4, 3, 1, 15, 2, 2.0) && Levels.Get(0).Number == 1 && Levels.Get(9).Number == 5);
Check("two finished orders go up a level", Progress.Start.Finish() == new Progress(1, 1) && Progress.Start.Finish().Finish() == new Progress(2, 0));
Check("level 5 is the top", new Progress(5, 1).Finish() == new Progress(5, 0));
Check("a missed deadline goes down a level", new Progress(3, 1).Miss() == new Progress(2, 0) && Progress.Start.Miss() == new Progress(1, 0));

// Making orders

var kitchen = new FakeKitchen(new() { ["weed"] = ["calm"], ["meth"] = [], ["mix"] = ["calm", "spicy", "glow"] }, ["cola", "soap", "chili", "gum", "oil", "paste"]);
string problem = "";
for (int i = 0; i < 5000 && problem == ""; i++)
{
    var level = Levels.Get(1 + i % 5);
    if (OrderMaker.Make(kitchen, level, rng) is not { } r) { problem = "no order"; break; }
    var made = kitchen.Start(r.Product);
    foreach (var item in r.Ingredients) made = kitchen.Mix(r.Product, made, item);
    if (r.Wanted.Length != level.Wanted || r.Amount != level.Amount || r.Days != level.Days) problem = $"wrong level: {r}";
    if (r.Banned.Length > level.Banned) problem = "too many banned";
    if (!r.Wanted.All(made.Contains) || r.Banned.Any(made.Contains)) problem = "can't be made";
    if (r.Wanted.Concat(r.Banned).Distinct().Count() != r.Wanted.Length + r.Banned.Length) problem = "repeated effect";
    if (r.Pay != Math.Max(10, (int)Math.Round(kitchen.Value(r.Product, made) * r.Amount * level.Pay / 10) * 10)) problem = "wrong pay";
}
Check($"5000 orders can all be made {problem}", problem == "");
Check("banned effects do turn up", Enumerable.Range(0, 50).Any(_ => OrderMaker.Make(kitchen, Levels.Get(5), rng)!.Banned.Length == 2));
Check("no products, no order", OrderMaker.Make(new FakeKitchen(new(), ["cola"]), Levels.Get(1), rng) == null);
Check("a new crew gets an easier order", OrderMaker.Make(new FakeKitchen(new() { ["weed"] = ["calm"] }, []), Levels.Get(5), rng) is { Amount: 5, Wanted: ["calm"], Ingredients: [] });
Check("nothing with effects, no order", OrderMaker.Make(new FakeKitchen(new() { ["weed"] = [] }, []), Levels.Get(5), rng) == null);

Console.WriteLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
return failed;

/// <summary>Every ingredient adds its own effect; chili also turns calm into wired.</summary>
sealed class FakeKitchen(Dictionary<string, string[]> products, string[] ingredients) : IKitchen
{
    public IReadOnlyList<string> Products => products.Keys.ToList();
    public IReadOnlyList<string> Ingredients => ingredients;
    public IReadOnlyList<string> Start(string product) => products[product];
    public IReadOnlyList<string> Mix(string product, IReadOnlyList<string> effects, string ingredient) =>
        effects.Select(e => ingredient == "chili" && e == "calm" ? "wired" : e).Append("fx-" + ingredient).Distinct().Take(8).ToList();
    public float Value(string product, IReadOnlyList<string> effects) => 35f * (1 + 0.21f * effects.Count);
}
