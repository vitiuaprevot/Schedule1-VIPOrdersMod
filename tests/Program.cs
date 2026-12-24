using VipOrders.Core;

int failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {name}"); if (!ok) failed++; }

const int Day = 1440, FourPm = 16 * 60;
var foods = new Dictionary<string, string[]> { ["good"] = ["calm", "glow"], ["plain"] = ["glow"], ["bad"] = ["calm", "spicy"] };
string[]? EffectsOf(string id) => foods.GetValueOrDefault(id);
Order Make(string id = "o1", bool cop = false, bool anyTime = false, int at = 600) => new(id, "vip_dez", ["calm"], ["spicy"], 5, 500, 3, "spot", cop ? Kind.Sting : Kind.Real, at, 0, anyTime);
OrderBook Open(bool cop = false, bool anyTime = false) { var b = new OrderBook(new Random(1)); b.Offer(Make(cop: cop, anyTime: anyTime)); b.Accept("o1", 600); return b; }
HandoverRequest Ask(string id, string who = "A", int units = 5, string order = "o1", params string[] products) => new(id, order, who, units, products.Length == 0 ? ["good"] : products, "vip_dez");
HandoverResult Give(OrderBook b, HandoverRequest r, int now = FourPm) => b.HandOver(r, now, EffectsOf);

var real = Open();
var first = Give(real, Ask("r1", "A"));
var second = Give(real, Ask("r2", "B"));
Check("a real client pays the full price", first is { Outcome: Outcome.Paid, Pay: 500, Units: 5, Seller: "A" });
Check("both hand over at once: only the first is paid", second is { Outcome: Outcome.Refused, Pay: 0, Units: 0 });
Check("the same request twice gets the same answer", Give(real, Ask("r1", "A")) == first);
Check("a paid order counts once", real.Progress == new Progress(1, 1));

var cop = Open(cop: true);
Check("a cop takes the product and pays nothing", Give(cop, Ask("r1")) is { Outcome: Outcome.Busted, Pay: 0, Units: 5 });
Check("a busted order is over and the level stays", Give(cop, Ask("r2")).Outcome == Outcome.Refused && cop.Progress == Progress.Start);

bool Refused(HandoverRequest r, int now = FourPm) { var b = Open(); return Give(b, r, now).Outcome == Outcome.Refused && b.Stage == Stage.Open; }
Check("wrong amount is refused", Refused(Ask("r1", units: 4)));
Check("an old order's id is refused", Refused(Ask("r1", order: "old")));
Check("a missing effect is refused", Refused(Ask("r1", products: "plain")));
Check("a banned effect is refused", Refused(Ask("r1", products: "bad")));
Check("one bad product among good ones is refused", Refused(Ask("r1", products: ["good", "bad"])));
Check("an unknown product is refused", Refused(Ask("r1", products: "nope")));
Check("no product is refused", Refused(new HandoverRequest("r1", "o1", "A", 5, [], "vip_dez")));
Check("too early in the day is refused", Refused(Ask("r1"), FourPm - 1));
Check("after the deadline is refused", Refused(Ask("r1"), 4 * Day + FourPm));
Check("test orders can be met at any hour", Give(Open(anyTime: true), Ask("r1"), 610).Outcome == Outcome.Paid);
var picky = Open();
Give(picky, Ask("r1", products: "bad"));
Check("a refused handover can be tried again", Give(picky, Ask("r2")).Outcome == Outcome.Paid);

var fresh = new OrderBook(new Random(1));
fresh.Offer(Make());
Check("can't hand over before accepting", Give(fresh, Ask("r1")).Outcome == Outcome.Refused);
Check("one order at a time", !fresh.Offer(Make("o2")));
Check("passing ends it for free", fresh.Pass("o1", 700) && !fresh.Accept("o1", 700) && fresh.Progress == Progress.Start && fresh.Offer(Make("o3")));
fresh.Clear();
Check("clearing forgets everything", fresh.Current == null && fresh.Stage == Stage.None && fresh.NextOfferAt == 0);

var offered = new OrderBook(new Random(1));
offered.Offer(Make(at: 600));
Check("an offer lasts 12 hours", offered.PassTime(600 + 719) == Change.None && offered.Stage == Stage.Offered && offered.PassTime(600 + 720) == Change.Expired && offered.Progress == Progress.Start);
Check("a late yes is too late", !offered.Accept("o1", 600 + 721));
var stale = new OrderBook(new Random(1));
stale.Offer(Make(at: 600));
Check("saying yes in the moment it expires doesn't work", !stale.Accept("o1", 600 + 720));

var late = new OrderBook(new Random(1));
late.Restore(null, Stage.None, new Progress(3, 1), 0);
late.Offer(Make(at: 2 * Day + 540));
late.Accept("o1", 2 * Day + 600);
Check("three days means midnight after the third day", late.Current!.Deadline == 6 * Day);
Check("open until the deadline", late.PassTime(6 * Day - 1) == Change.None && late.Stage == Stage.Open);
Check("sleeping past it counts as one miss", late.PassTime(20 * Day) == Change.Missed && late.PassTime(20 * Day) == Change.None && late.Progress == new Progress(2, 0));

bool gaps = true;
for (int i = 0; i < 1000; i++)
{
    var b = new OrderBook(rngFor(i));
    int now = i * 37;
    b.Offer(Make(at: now));
    b.Pass("o1", now);
    int days = b.NextOfferAt / Day - now / Day, minute = b.NextOfferAt % Day;
    if (days is < 3 or > 5 || minute is < 540 or > 1080) gaps = false;
}
Random rngFor(int seed) => new(seed);
Check("the next order comes 3 to 5 days later, in the daytime", gaps);
var newCrew = new OrderBook(new Random(1));
newCrew.PassTime(3 * Day + 100);
Check("a new crew hears back the next day", newCrew.NextOfferAt / Day == 4);
int planned = newCrew.NextOfferAt;
newCrew.PassTime(3 * Day + 101);
Check("and the plan doesn't keep changing", newCrew.NextOfferAt == planned);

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

string Text(object? o) => System.Text.Json.JsonSerializer.Serialize(o);
var odd = Make() with { Spot = "Behind \"Bob's\" | 50%, left" };
var shared = SharedOrder.From(odd, Stage.Open);
Check("an order survives the trip", Text(Wire.ReadOrder(Wire.Write(shared))) == Text(shared));
var plainOrder = SharedOrder.From(odd with { Banned = [] }, Stage.Offered);
Check("so does one with nothing banned", Text(Wire.ReadOrder(Wire.Write(plainOrder))) == Text(plainOrder));
var oddAsk = Ask("r1", products: ["50% off, \"A|B\"", "ok"]);
Check("oddly named products survive the trip", Text(Wire.ReadRequest(Wire.Write(oddAsk))) == Text(oddAsk));
Check("results survive the trip", Wire.ReadResult(Wire.Write(first)) == first);
Check("junk and old messages are ignored", Wire.ReadOrder("") == null && Wire.ReadOrder("o1|2|5|500") == null && Wire.ReadOrder("a|9|c|w|b|1|1|s|0") == null && Wire.ReadRequest("r|o|A|5") == null && Wire.ReadResult(null) == null);
Check("a cop's order looks the same to the other player", Wire.Write(SharedOrder.From(Make(cop: true), Stage.Open)) == Wire.Write(SharedOrder.From(Make(), Stage.Open)));

SaveData? Reload(SaveData d) => System.Text.Json.JsonSerializer.Deserialize<SaveData>(Text(d));
bool kept = true;
foreach (var stage in new[] { Stage.None, Stage.Offered, Stage.Open, Stage.Done })
{
    var before = new OrderBook(new Random(1));
    before.Restore(stage == Stage.None ? null : Make(cop: true) with { Deadline = 5000 }, stage, new Progress(4, 1), 9999);
    var after = new OrderBook(new Random(1));
    Reload(SaveData.From(before, new() { ["vip_dez"] = ["calm"] }))!.ApplyTo(after);
    kept &= Text(after.Current) == Text(before.Current) && after.Stage == stage && after.Progress == before.Progress && after.NextOfferAt == 9999;
}
Check("saving and loading keeps the order at every stage", kept);
Check("and remembers a regular's last order", Reload(SaveData.From(Open(), new() { ["vip_dez"] = ["calm"] }))!.LastOrders["vip_dez"] is ["calm"]);
var broken = new OrderBook(new Random(1));
new SaveData { Stage = Stage.Open, Level = 99, Finished = -4, NextOfferAt = -5, Order = null }.ApplyTo(broken);
Check("a damaged save is made safe", broken.Stage == Stage.None && broken.Progress == new Progress(5, 0) && broken.NextOfferAt == 0);
var halfOrder = new OrderBook(new Random(1));
new SaveData { Stage = Stage.Open, Level = 2, Order = Make() with { Wanted = null! } }.ApplyTo(halfOrder);
Check("a half-saved order is dropped", halfOrder.Stage == Stage.None && halfOrder.Current == null);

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

// How they text

string Named(string id) => id switch { "calm" => "Calming", "glow" => "Glowing", _ => "Spicy" };
var big = Make() with { Wanted = ["calm", "glow"], Banned = ["spicy"], Amount = 15, Pay = 2340, Days = 2 };
bool Has(string text, params string[] parts) => parts.All(p => text.Contains(p, StringComparison.OrdinalIgnoreCase)) && !text.Contains('{');
IEnumerable<string> EveryOffer(Order o) => Enumerable.Range(0, 60).Select(i => Voices.Offer(o with { Odd = i % 2 == 0 }, Named, rng));
var everyone = Voices.Regulars.Append(Voices.Stranger).ToList();
Check("five regulars and a stranger, all different", Voices.Regulars.Count == 5 && everyone.Select(v => v.Id).Distinct().Count() == 6 && everyone.SelectMany(v => v.Offers.Concat(v.OddOffers)).Distinct().Count() == everyone.Sum(v => v.Offers.Length + v.OddOffers.Length));
Check("every offer says what, how much and the pay", everyone.All(v => EveryOffer(big with { Contact = v.Id }).All(t => Has(t, "15", "2,340", "Calming", "Glowing", "Spicy", "2 days"))));
Check("nothing banned means it isn't mentioned", everyone.All(v => EveryOffer(big with { Contact = v.Id, Banned = [] }).All(t => !t.Contains("no ", StringComparison.OrdinalIgnoreCase) && !t.Contains("Spicy"))));
Check("details say where and when", everyone.All(v => Has(Voices.Details(big with { Contact = v.Id }, "behind the diner"), "behind the diner", "4pm", "midnight")));
Check("Marlow never uses capitals", new[] { Voices.Offer(big with { Contact = "vip_marlow" }, Named, rng), Voices.Details(big with { Contact = "vip_marlow" }, "Behind the Diner"), Voices.Get("vip_marlow").Missed }.All(t => t == t.ToLowerInvariant()));
Check("an unknown contact is treated as a stranger", Voices.Get("who?") == Voices.Stranger);
int regulars = 0; bool repeated = false; string? lastOne = null;
for (int i = 0; i < 10000; i++)
{
    var v = Voices.Pick(rng, lastOne);
    if (v != Voices.Stranger) { regulars++; repeated |= v.Id == lastOne; lastOne = v.Id; }
}
Check($"about half are regulars ({regulars / 100}%), never the same one twice running", regulars is > 4700 and < 5300 && !repeated);

// Where the client is

var meetup = new Meetup();
Check("the client comes when it's time", meetup.Next("dez", "diner", false, 90) == new Move(null, true));
Check("and stays put", meetup.Next("dez", "diner", true, 1) == new Move(null, false));
Check("comes back if the game moved them", meetup.Next("dez", "diner", false, 90) == new Move(null, true));
Check("a new spot moves the same client, even with someone near", meetup.Next("dez", "docks", true, 1) == new Move(null, true));
Check("a new client replaces the old one, even with someone near", meetup.Next("june", "docks", true, 90) == new Move("dez", true));
Check("stays while the music's still on", meetup.Next(null, null, true, 0) == new Move(null, false));
Check("goes as soon as it's over", meetup.Next(null, null, false, 0) == new Move("june", false));
Check("and only once", meetup.Next(null, null, false, 0) == new Move(null, false));

// Nobody stands around

Check("they take the nearest door", GoingIn.Best(new WayIn[] { new(1, 50, 90), new(2, 20, 90) }).First().Id == 2);
Check("but not past a player", GoingIn.Best(new WayIn[] { new(1, 50, 90), new(2, 20, 5) }).First().Id == 1);
Check("unless the other one's far away", GoingIn.Best(new WayIn[] { new(1, 90, 95), new(2, 20, 5) }).First().Id == 2);
Check("with nobody near they're indoors at once", GoingIn.Next(0, false, false, false, 60) == GoStep.Enter);
Check("even if they were knocked out", GoingIn.Next(0, false, true, false, 60) == GoStep.Enter);
Check("with someone near they walk there", GoingIn.Next(0, true, false, false, 60) == GoStep.Walk);
Check("and go in at the door", GoingIn.Next(30, true, false, false, 1.5f) == GoStep.Enter);
Check("they finish a fight or a talk first", GoingIn.Next(30, true, false, true, 1.5f) == GoStep.Wait);
Check("knocked out, they lie there for a bit", GoingIn.Next(5, true, true, false, 60) == GoStep.Wait);
Check("and then get up", GoingIn.Next(21, true, true, false, 60) == GoStep.GetUp);
Check("nobody's stuck outside for long", GoingIn.Next(91, true, false, false, 60) == GoStep.Enter);

// Either player can answer a text

OrderBook Offered() { var b = new OrderBook(new Random(1)); b.Offer(Make()); return b; }
string offerId = Make().Id;
int soon = Make().OfferedAt + 10, tooLate = Make().OfferedAt + OrderBook.OfferLasts + 10;

var both = Offered();
Check("a yes takes the order", both.Reply(offerId, Word.Accept, soon) == Answered.Accepted && both.Stage == Stage.Open);
Check("a second yes changes nothing", both.Reply(offerId, Word.Accept, soon) == Answered.Ignored && both.Stage == Stage.Open);
Check("a pass after a yes changes nothing", both.Reply(offerId, Word.Pass, soon) == Answered.Ignored && both.Stage == Stage.Open);
var no = Offered();
Check("a no passes on it", no.Reply(offerId, Word.Pass, soon) == Answered.Passed && no.Stage == Stage.Done);
Check("a second no changes nothing", no.Reply(offerId, Word.Pass, soon) == Answered.Ignored);
Check("a yes after a pass is too late, told once", no.Reply(offerId, Word.Accept, soon) == Answered.TooLate && no.Reply(offerId, Word.Accept, soon) == Answered.Ignored);
var gone = Offered();
gone.PassTime(tooLate);
Check("a yes after it expired is too late", gone.Reply(offerId, Word.Accept, tooLate) == Answered.TooLate);
Check("an answer to an older order can't take this one", Offered() is var newer && newer.Reply("older", Word.Accept, soon) == Answered.TooLate && newer.Stage == Stage.Offered);
var yes = new OfferReply("o|1", Word.CallOff);
Check("every leftover text gets told", Offered() is var other && other.Reply("", Word.Accept, soon) == Answered.TooLate && other.Reply("", Word.Accept, soon) == Answered.TooLate);
Check("replies survive the trip", Wire.ReadReply(Wire.Write(yes)) == yes && Wire.ReadReply("") == null && Wire.ReadReply("a|maybe") == null && Wire.ReadReply("a|99") == null);

// What the client says when they won't take it

var fussy = SharedOrder.From(Make() with { Wanted = new[] { "energizing" }, Banned = new[] { "toxic" }, Amount = 5 }, Stage.Open);
string Shown(string id) => char.ToUpper(id[0]) + id[1..];
Check("nothing packaged", Refusal.Say(fussy, 0, 0, Shown) == "I don't see anything packaged. I need 5 units with Energizing and no Toxic.");
Check("wrong product", Refusal.Say(fussy, 20, 0, Shown) == "That's not what I asked for. I need 5 units with Energizing and no Toxic.");
Check("not enough", Refusal.Say(fussy, 20, 3, Shown) == "You've only got 3 of what I want. I need 5.");
Check("can't make the exact amount", Refusal.Say(fussy, 20, 20, Shown) == "I need exactly 5, and I'm not splitting your packages.");

// Easy test orders

var shelf = new FakeKitchen(new() { ["sour"] = ["wired"], ["kush"] = ["calm"] }, ["cola"]);
Check("an easy order needs no mixing", OrderMaker.Easy(shelf, "calm") is { Wanted: ["calm"], Banned: [], Amount: 5, Product: "kush", Ingredients: [], Pay: > 0 });
Check("but only if they have the product", OrderMaker.Easy(shelf, "sleepy") == null);

// Map marker

Check("the marker says who and what", Voices.Marker(fussy with { Contact = "vip_priya" }, Shown) == "Priya: 5 x Energizing, no Toxic");
Check("a stranger's marker too", Voices.Marker(fussy with { Contact = Voices.Stranger.Id, Banned = [] }, Shown) == "Unknown Number: 5 x Energizing");

// Who the client really is

int stings = 0, setups = 0, inARow = 0, early = 0; var past = new History(0, false); bool lastBad = false;
for (int i = 0; i < 20000; i++)
{
    var kind = Clients.Roll(rng, past, true);
    bool bad = kind != Kind.Real;
    if (kind == Kind.Sting) stings++;
    if (kind == Kind.Setup) setups++;
    if (bad && lastBad) inARow++;
    lastBad = bad;
    past = new History(past.Orders + 1, bad);
    if (Clients.Roll(rng, new History(i % 2, false), true) != Kind.Real) early++;
}
Check($"about 1 in 5 are stings and 1 in 10 setups ({stings / 200}%, {setups / 200}%)", stings is > 3600 and < 4400 && setups is > 1700 and < 2300);
Check("never two in a row, and never in the first two orders", inARow == 0 && early == 0);
Check("a regular who hasn't bought anything yet is always real", Enumerable.Range(0, 5000).All(_ => Clients.Roll(rng, new History(9, false), false) == Kind.Real));
int Share(Func<bool> f) { int n = 0; for (int i = 0; i < 10000; i++) if (f()) n++; return n / 100; }
Check("half of stings sound off, and 1 in 6 real clients", Share(() => Clients.SoundsOff(rng, Kind.Sting, false)) is > 46 and < 54 && Share(() => Clients.SoundsOff(rng, Kind.Real, true)) is > 13 and < 20);
Check("a cop on a regular's phone usually sounds off", Share(() => Clients.SoundsOff(rng, Kind.Sting, true)) is > 64 and < 76);
Check("1 in 4 meetups move", Share(() => Clients.Moves(rng)) is > 22 and < 28);

var counted = new OrderBook(new Random(1));
counted.Offer(Make(cop: true)); counted.Pass("o1", 700);
Check("the book remembers the last client was bad", counted.History == new History(1, true));
counted.Offer(Make("o2", anyTime: true));
Check("test orders don't count", counted.History == new History(1, true));

// Asking a question

string[] effects = ["calm", "glow", "spicy"];
string Asked(Kind k, string who, string[]? last) => Questions.Answer(Voices.Get(who), k, last, ["Beth Penn", "Jessi Waters"], effects, Named, rng);
bool Names(string t) => t.Contains("Beth", StringComparison.OrdinalIgnoreCase) || t.Contains("Jessi", StringComparison.OrdinalIgnoreCase);
Check("real strangers usually name someone you know", Share(() => Names(Asked(Kind.Real, Voices.Stranger.Id, null))) is > 81 and < 89);
Check("cops usually can't", Share(() => Names(Asked(Kind.Sting, Voices.Stranger.Id, null))) is > 31 and < 39);
Check("real regulars usually remember", Share(() => Asked(Kind.Real, "vip_dez", ["glow"]).Contains("Glowing")) is > 81 and < 89);
Check("a cop with their phone usually doesn't", Share(() => Asked(Kind.Sting, "vip_dez", ["glow"]).Contains("Glowing")) is > 31 and < 39);
Check("answers are always finished text", everyone.All(v => Enumerable.Range(0, 200).All(i => Asked(i % 2 == 0 ? Kind.Real : Kind.Sting, v.Id, i % 3 == 0 ? null : ["glow", "calm"]) is { Length: > 3 } t && !t.Contains('{'))));
Check("nobody known yet still gets an answer", Questions.Answer(Voices.Stranger, Kind.Real, null, [], [], Named, rng) is { Length: > 3 });
Check("the question fits the client", Questions.Ask(false) == "Who sent you?" && Questions.Ask(true) == "What did you get last time?");

var asking = Offered();
Check("one question, and the offer stays open", asking.Reply(offerId, Word.Ask, soon) == Answered.Asked && asking.Reply(offerId, Word.Ask, soon) == Answered.Ignored && asking.Reply(offerId, Word.Accept, soon) == Answered.Accepted);

// Walking away

Check("calling off a real client counts as a missed deadline", Level3(false) is var r3 && r3.Reply("o1", Word.CallOff, FourPm) == Answered.CalledOff && r3.Progress == new Progress(2, 0) && r3.Stage == Stage.Done);
Check("calling off a cop is free", Level3(true) is var c3 && c3.Reply("o1", Word.CallOff, FourPm) == Answered.CalledOff && c3.Progress == new Progress(3, 1) && c3.Stage == Stage.Done);
Check("calling it off twice does nothing more", Level3(false) is var t3 && t3.Reply("o1", Word.CallOff, FourPm) == Answered.CalledOff && t3.Reply("o1", Word.CallOff, FourPm) == Answered.Ignored && t3.Progress == new Progress(2, 0));
Check("can't call off what you haven't taken", Offered().Reply(offerId, Word.CallOff, soon) == Answered.Ignored);
Check("not turning up for a cop is free too", Level3(true) is var m3 && m3.PassTime(9 * Day) == Change.Missed && m3.Progress == new Progress(3, 1));
OrderBook Level3(bool cop) { var b = new OrderBook(new Random(1)); b.Restore(null, Stage.None, new Progress(3, 1), 0); b.Offer(Make(cop: cop)); b.Accept("o1", 600); return b; }

Check("not turning up tells you whether you were right", Voices.Missed(Make(cop: true)) == Voices.CalledOff(Make(cop: true)) && Voices.Missed(Make()) == Voices.Get("vip_dez").Missed);

// Moved meetups and turning real

var moving = new OrderBook(new Random(1));
moving.Offer(Make() with { MovesTo = "docks" }); moving.Accept("o1", 600);
Check("nobody buys anything before the move", Give(moving, Ask("r0")).Outcome == Outcome.Refused);
Check("a meetup moves once", moving.MoveSpot() && moving.Current is { Spot: "docks", MovesTo: null } && !moving.MoveSpot());
var turned = Level3(true);
turned.TurnReal();
Check("with nobody to hide, the client is real", turned.Current!.Kind == Kind.Real && !turned.History.LastBad && Give(turned, Ask("r1")).Outcome == Outcome.Paid);
var kept3 = new OrderBook(new Random(1));
Reload(SaveData.From(counted, new()))!.ApplyTo(kept3);
Check("saves remember that too", kept3.History == counted.History);

// Hiding places

Place P(float x, float z, Cover cover = Cover.Corner, float player = 100) => new(x, 0, z, (float)Math.Sqrt(x * x + z * z), player, cover);
Check("too close, too far or too near a player is no good", HidingPlaces.Choose([P(5, 0), P(50, 0), P(20, 0, player: 10)], 2).Count == 0);
Check("corners come first", HidingPlaces.Choose([P(20, 0, Cover.Open), P(0, 20, Cover.Behind), P(-20, 0)], 1) is [{ X: -20 }]);
Check("two hiders aren't side by side", HidingPlaces.Choose([P(20, 0), P(21, 0), P(0, 20)], 2) is [{ X: 20 }, { Z: 20 }]);
Check("one is enough if that's all there is", HidingPlaces.Choose([P(20, 0), P(21, 0)], 2).Count == 1);

// Officers already out on the streets, for when the station's empty

Cop C(int id, Duty duty, bool awake = true, float player = 100) => new(id, duty, awake, player);
Check("nobody chasing, driving or knocked out is taken", Borrowing.Choose([C(1, Duty.Busy), C(2, Duty.None, awake: false)], 2).Count == 0);
Check("nobody a player could see is taken", Borrowing.Choose([C(1, Duty.Patrol, player: 30)], 2).Count == 0);
Check("spare officers first, then patrols, then guards", Borrowing.Choose([C(1, Duty.Guard), C(2, Duty.Patrol), C(3, Duty.None), C(4, Duty.Checkpoint)], 4) is [3, 2, 1, 4]);
Check("only as many as needed are taken", Borrowing.Choose([C(1, Duty.Patrol), C(2, Duty.Patrol)], 1) is [1]);

// Setups

OrderBook Trap() { var b = new OrderBook(new Random(1)); b.Restore(null, Stage.None, new Progress(3, 1), 0); b.Offer(Make() with { Kind = Kind.Setup }); b.Accept("o1", 600); return b; }
var robbed = Trap();
Check("a robber's client pays nothing and the level stays", Give(robbed, Ask("r1")) is { Outcome: Outcome.Robbed, Pay: 0, Units: 5 } && robbed.Progress == new Progress(3, 1) && robbed.Stage == Stage.Done);
Check("knocking the robber out gives it back once", robbed.GiveBack("r1") is { Outcome: Outcome.Returned, Seller: "A", Units: 5 } && robbed.GiveBack("r1") == null);
var paid = Open(); Give(paid, Ask("r1"));
var stolenFor = Trap();
Give(stolenFor, Ask("r1"));
Check("a robber who gets away keeps it", stolenFor.Keep("r1") is { Outcome: Outcome.Kept, Seller: "A" } && stolenFor.Keep("r1") == null && stolenFor.GiveBack("r1") == null);
Check("that news survives the trip", Wire.ReadResult(Wire.Write(new HandoverResult("r1", "A", Outcome.Kept, 5, 0)))?.Outcome == Outcome.Kept);
Check("nothing comes back from a normal deal", paid.GiveBack("r1") == null && paid.GiveBack("nope") == null);
var scared = Trap();
Check("knocking them out first ends the order for free", scared.GiveUp(FourPm) && scared.Stage == Stage.Done && scared.Progress == new Progress(3, 1) && !scared.GiveUp(FourPm));
Check("a returned result survives the trip", Wire.ReadResult(Wire.Write(new HandoverResult("r1", "A", Outcome.Returned, 5, 0))) == new HandoverResult("r1", "A", Outcome.Returned, 5, 0));
Check("calling off a robber is free, and doesn't sound like the police", Trap() is var off && off.Reply("o1", Word.CallOff, FourPm) == Answered.CalledOff && off.Progress == new Progress(3, 1) && !Voices.CalledOff(off.Current!).Contains("units") && !Voices.CalledOff(off.Current!).Contains("legit"));

// Tails

Check("1 in 6 real deals gets a tail", Share(() => Clients.GetsTail(rng)) is > 13 and < 20);
Check("being watched doubles stings", Share(() => Clients.Roll(rng, new History(9, false, 3), true) == Kind.Sting) is > 53 and < 61 && Share(() => Clients.Roll(rng, new History(9, false), true) == Kind.Sting) is > 25 and < 32);
Check("but never two bad ones in a row", Enumerable.Range(0, 3000).All(_ => Clients.Roll(rng, new History(9, true, 3), true) == Kind.Real));
var hot = new OrderBook(new Random(1));
hot.LedHome();
var left = new List<int>();
foreach (var id in new[] { "a", "b", "c", "d" }) { hot.Offer(Make(id)); hot.Pass(id, 700); left.Add(hot.History.Watched); }
Check("for three orders", left is [2, 1, 0, 0]);
var hotKept = new OrderBook(new Random(1));
hot.LedHome();
Reload(SaveData.From(hot, new()))!.ApplyTo(hotKept);
Check("and it's saved", hotKept.History.Watched == 3);

TailEnd Follow(Tail t, int seconds, float metres, bool home = false) { var end = TailEnd.None; for (int i = 0; i < seconds * 2 && end == TailEnd.None; i++) end = t.Tick(0.5f, metres, home); return end; }
Check("lost after 20 seconds far away", Follow(new Tail(), 19, 70) == TailEnd.None && Follow(new Tail(), 21, 70) == TailEnd.Lost);
var close = new Tail();
Check("coming back resets that", Follow(close, 15, 70) == TailEnd.None && Follow(close, 1, 30) == TailEnd.None && Follow(close, 15, 70) == TailEnd.None);
Check("gives up after 5 minutes", Follow(new Tail(), 299, 20) == TailEnd.None && Follow(new Tail(), 301, 20) == TailEnd.GaveUp);
var led = new Tail();
Check("leading them home counts", Follow(led, 11, 20) == TailEnd.None && Follow(led, 1, 20, true) == TailEnd.LedHome);
var farBack = new Tail();
Check("but not if they're too far back to see", Follow(farBack, 11, 20) == TailEnd.None && Follow(farBack, 1, 70, true) == TailEnd.None);
Check("nor if you were home before they'd followed you anywhere", Follow(new Tail(), 60, 20, true) == TailEnd.None);
Check("walks when far, waits when close", Tail.Step(30) == Pace.Closer && Tail.Step(20) == Pace.Stay && Tail.Step(10) == Pace.Back);
Check("a text says how it ended", new[] { TailEnd.Lost, TailEnd.GaveUp, TailEnd.LedHome }.Select(e => Voices.AfterTail("vip_dez", e)).Distinct().Count() == 3);

// Reminders

const int FourPmOfDay = 16 * 60;
var nudges = new Nudges();
var going = SharedOrder.From(Make() with { Deadline = 4 * Day }, Stage.Open);
Check("nothing to say at first", nudges.Next(going, Day, () => false) == Nudge.None);
Check("says once when you're carrying enough", nudges.Next(going, Day, () => true) == Nudge.Carrying && nudges.Next(going, Day, () => true) == Nudge.None);
Check("and again only after you've put it down", nudges.Next(going, Day, () => false) == Nudge.None && nudges.Next(going, Day, () => true) == Nudge.Carrying);
Check("the last day starts at 4pm", nudges.Next(going, 3 * Day + FourPmOfDay - 1, () => true) == Nudge.None && nudges.Next(going, 3 * Day + FourPmOfDay, () => true) == Nudge.LastDay && nudges.Next(going, 3 * Day + FourPmOfDay + 5, () => true) == Nudge.None);
Check("nothing once it's over", nudges.Next(going with { Stage = Stage.Done }, 3 * Day + 1000, () => true) == Nudge.None && nudges.Next(null, 0, () => true) == Nudge.None);
Check("a new order gets its own", nudges.Next(going with { Id = "o2" }, Day, () => true) == Nudge.Carrying);

// Levels on screen

var news = new LevelNews();
var levelTwo = going with { Level = 2 };
Check("no news about the level you start at", news.Next(null) == null && news.Next(levelTwo) == null);
Check("says once when it changes", news.Next(levelTwo with { Level = 3 }) == (2, 3) && news.Next(levelTwo with { Level = 3 }) == null && news.Next(null) == null && news.Next(levelTwo) == (3, 2));
Check("the level survives the trip", Wire.ReadOrder(Wire.Write(levelTwo))?.Level == 2);

// Test orders

var testing = new OrderBook(new Random(1));
testing.Restore(null, Stage.None, new Progress(2, 1), 9000);
testing.Offer(Make(anyTime: true)); testing.Accept("o1", 600); testing.HandOver(Ask("r1"), 610, _ => ["calm"]);
Check("a test order doesn't count towards levels or delay real ones", testing.Stage == Stage.Done && testing.Progress == new Progress(2, 1) && testing.NextOfferAt == 9000);
testing.Offer(Make("o2", anyTime: true)); testing.Accept("o2", 600);
Check("nor does missing one", testing.PassTime(20 * Day) == Change.Missed && testing.Progress == new Progress(2, 1));

// Different versions

var waiting = Open();
int due = waiting.Current!.Deadline;
waiting.HoldDeadline(due - 1);
Check("a deadline that isn't up stays put", waiting.Current!.Deadline == due);
waiting.HoldDeadline(due + 5);
Check("nobody misses one while orders are paused", waiting.PassTime(due + 5) == Change.None && waiting.Current!.Deadline == due + Day);
var pause = new Pause();
Check("a friend gets time to load in", !pause.Tick("blank", 0) && !pause.Tick("blank", 89) && !pause.On);
Check("then it pauses and says so once", pause.Tick("blank", 90) && pause.On && !pause.Tick("blank", 91) && pause.On);
Check("and carries on once it's sorted", !pause.Tick(null, 92) && !pause.On && !pause.Tick("blank", 93) && !pause.On);

// Pop-ups: the game cuts the text off after about 22 letters

var popups = new[] { Popups.Carrying("Otis"), Popups.LastDay("Otis"), Popups.Level(1, 2), Popups.Level(5, 4), Popups.Paused, Popups.RobberGone, Popups.GotItBack, Popups.NoRoom };
foreach (var (title, text) in popups) Check($"\"{title}: {text}\" fits", title.Length is > 0 and <= 22 && text.Length is > 0 and <= 22);
Check("a reminder says who it's about", Popups.Carrying("Otis").Title == "Otis" && Popups.LastDay("Otis").Title == "Otis");
Check("a level change says which way", Popups.Level(1, 2).Text == "Up to level 2" && Popups.Level(5, 4).Text == "Down to level 4");

// Call-outs
Seen See(int i, float metres, float off, bool clear = true) => new(i, metres, off, clear);
Check("calls out whoever is closest to the crosshair", Aim.Pick([See(1, 20, 2f), See(2, 30, 0.5f), See(3, 5, 4f)]) == 2);
Check("not someone behind a wall", Aim.Pick([See(1, 20, 0f, false)]) == null);
Check("not someone too far away to make out", Aim.Pick([See(1, 71, 0f)]) == null && Aim.Pick([See(1, 69, 0f)]) == 1);
Check("someone close up is a bigger target", Aim.Pick([See(1, 2, 12f)]) == 1 && Aim.Pick([See(1, 40, 12f)]) == null);
Check("nobody there", Aim.Pick([]) == null);
var call = new CallOut("c1", "Bob | \"B\"", true, -11.5f, 0.06f, 34.57f);
Check("a call-out survives the trip", Wire.ReadCallOut(Wire.Write(call)) is { } c1 && c1.Id == "c1" && c1.Caller == call.Caller && c1.Cop && MathF.Abs(c1.X - call.X) < 0.02f && MathF.Abs(c1.Y - call.Y) < 0.02f && MathF.Abs(c1.Z - call.Z) < 0.02f);
var culture = System.Globalization.CultureInfo.CurrentCulture;
System.Globalization.CultureInfo.CurrentCulture = new("de-DE");
Check("whatever language the computer uses", Wire.ReadCallOut(Wire.Write(call)) is { } c2 && MathF.Abs(c2.X + 11.5f) < 0.02f);
System.Globalization.CultureInfo.CurrentCulture = culture;
Check("junk call-outs are ignored", Wire.ReadCallOut("") == null && Wire.ReadCallOut("c|b|1|x|0|0") == null);
Check("says how far and which way from the client", Popups.CalledOut(true, 16f, 16f, 0, 0) == ("Near the client", "Cop, 23 m NE") && Popups.CalledOut(false, -20f, 0f, 0, 0) == ("Near the client", "Shady guy, 20 m W") && Popups.CalledOut(false, 1f, -20f, 0, 0).Text == "Shady guy, 20 m S");
Check("away from any client it counts from where you are", Popups.CalledOut(true, 90f, 0f, 0f, 45f) == ("From where you are", "Cop, 45 m N") && Popups.CalledOut(false, null, null, -30f, 0f) == ("From where you are", "Shady guy, 30 m W") && Popups.CalledOut(true, 10f, 0f, 500f, 0f).Title == "Near the client");
bool fits = true;
for (int a = 0; a < 360; a += 5) for (int m = 1; m < 200; m += 7) foreach (var isCop in new[] { true, false })
    if (Popups.CalledOut(isCop, m * MathF.Sin(a), m * MathF.Cos(a), 9 * m * MathF.Sin(a), 9 * m * MathF.Cos(a)) is var p && (p.Text.Length > 22 || p.Title.Length > 22)) fits = false;
Check("every call-out fits in the pop-up", fits);
var board = new CallOutBoard();
Check("each call-out shows once", board.Add(call) && !board.Add(call));

// Two-person jobs

Order Pair(Kind lead = Kind.Real, Kind partner = Kind.Real) => Make() with { Kind = lead, Partner = new Drop("vip_june", "docks", partner) };
OrderBook Job(Kind lead = Kind.Real, Kind partner = Kind.Real) { var b = new OrderBook(new Random(1)); b.Restore(null, Stage.None, new Progress(3, 0), 0); b.Offer(Pair(lead, partner)); b.Accept("o1", 600); return b; }
HandoverRequest To(string id, string client, string who = "A") => Ask(id, who) with { Contact = client };
var duo = Job();
var h1 = Give(duo, To("r1", "vip_june", "B"));
Check("the first half pays and the order stays open", h1 is { Outcome: Outcome.Paid, Pay: 500, Seller: "B" } && duo.Stage == Stage.Open && duo.Progress == new Progress(3, 0));
Check("the same client can't be served twice", Give(duo, To("r2", "vip_june")).Outcome == Outcome.Refused && duo.Stage == Stage.Open);
var h2 = Give(duo, To("r3", "vip_dez"), FourPm + 30);
Check("the second within 30 minutes pays the bonus too", h2 is { Outcome: Outcome.Paid, Pay: 1000 } && duo.Stage == Stage.Done);
Check("and the job counts as one order", duo.Progress == new Progress(3, 1));
Check("the same request still gets the same answer", Give(duo, To("r1", "vip_june", "B")) == h1);
Check("a minute late pays the normal price", Job() is var slow && Give(slow, To("a", "vip_dez")).Pay == 500 && Give(slow, To("b", "vip_june"), FourPm + 31) is { Outcome: Outcome.Paid, Pay: 500 } && slow.Progress == new Progress(3, 1));
Check("a client who isn't part of it gets nothing", Give(Job(), To("a", "vip_otis")).Outcome == Outcome.Refused);
Check("one bad half: the other still pays, with no bonus", Job(partner: Kind.Sting) is var t1 && Give(t1, To("a", "vip_june")).Outcome == Outcome.Busted && t1.Stage == Stage.Open && Give(t1, To("b", "vip_dez")) is { Outcome: Outcome.Paid, Pay: 500 } && t1.Progress == new Progress(3, 1));
Check("the good half first, then the trap", Job(partner: Kind.Setup) is var t2 && Give(t2, To("a", "vip_dez")).Outcome == Outcome.Paid && Give(t2, To("b", "vip_june")) is { Outcome: Outcome.Robbed, Pay: 0 } && t2.Stage == Stage.Done && t2.Progress == new Progress(3, 1));
Check("a job with a bad half counts as a bad order", Job(partner: Kind.Sting).History.LastBad && Job(lead: Kind.Sting).History.LastBad && !Job().History.LastBad);
Check("calling off a real job costs a level, once", Job() is var o1 && o1.Reply("o1", Word.CallOff, FourPm) == Answered.CalledOff && o1.Progress == new Progress(2, 0));
Check("calling off one with a trap is free", Job(partner: Kind.Sting) is var o2 && o2.Reply("o1", Word.CallOff, FourPm) == Answered.CalledOff && o2.Progress == new Progress(3, 0));
Check("so is stopping after one paid half", Job() is var o3 && Give(o3, To("a", "vip_dez")).Outcome == Outcome.Paid && o3.PassTime(9 * Day) == Change.Missed && o3.Progress == new Progress(3, 0));
Check("beating the robber first ends only that half", Job(partner: Kind.Setup) is var g1 && g1.GiveUp(FourPm) && g1.Stage == Stage.Open && g1.Current is { Contact: "vip_dez", Partner: null } && Give(g1, To("a", "vip_dez")).Outcome == Outcome.Paid);
Check("when the lead leaves, the partner takes over", Job(lead: Kind.Setup) is var g2 && g2.GiveUp(FourPm) && g2.Current is { Contact: "vip_june", Spot: "docks", Kind: Kind.Real, Partner: null });
Check("a trap with nobody to find turns real", Job(partner: Kind.Sting) is var n1 && Turned(n1) && n1.Current!.Trap() == null && !n1.History.LastBad);
bool Turned(OrderBook b) { b.TurnReal(); return true; }
Check("a robbed half can be given back", Job(partner: Kind.Setup) is var g3 && Give(g3, To("a", "vip_june")).Outcome == Outcome.Robbed && g3.GiveBack("a") is { Outcome: Outcome.Returned } && g3.Stage == Stage.Open);

var halfway = Job(); Give(halfway, To("a", "vip_dez"));
foreach (var (name, book) in new[] { ("a job", Job(partner: Kind.Sting)), ("half a job", halfway) })
{
    var after = new OrderBook(new Random(1));
    Reload(SaveData.From(book, new()))!.ApplyTo(after);
    Check($"{name} survives saving", Text(after.Current) == Text(book.Current) && after.Stage == Stage.Open);
}
var badHalf = new OrderBook(new Random(1));
new SaveData { Stage = Stage.Open, Level = 2, Order = Pair() with { Partner = new Drop(null!, "docks", Kind.Real) } }.ApplyTo(badHalf);
Check("a job with a damaged half is dropped", badHalf.Current == null);
var oldSave = System.Text.Json.JsonSerializer.Deserialize<SaveData>("{\"Stage\":2,\"Order\":{\"Id\":\"o1\",\"Contact\":\"vip_dez\",\"Wanted\":[\"calm\"],\"Banned\":[],\"Amount\":5,\"Pay\":500,\"Days\":3,\"Spot\":\"s\",\"Kind\":0,\"OfferedAt\":1,\"Deadline\":9999,\"AnyTime\":false,\"Odd\":false,\"MovesTo\":null,\"Asked\":false}}")!;
Check("an order saved by 0.9.2 still loads", Text(oldSave.Order) == Text(oldSave.Order! with { Partner = null, BonusUntil = 0, HalfPaid = false }) && oldSave.Order!.Amount == 5);

var sharedJob = SharedOrder.From(Pair(), Stage.Open);
Check("the other player sees both places", Text(Wire.ReadOrder(Wire.Write(sharedJob))) == Text(sharedJob) && sharedJob is { PartnerContact: "vip_june", PartnerSpot: "docks" });
Check("but not which one is bad", Wire.Write(sharedJob) == Wire.Write(SharedOrder.From(Pair(partner: Kind.Sting), Stage.Open)) && Wire.Write(sharedJob) == Wire.Write(SharedOrder.From(Pair(lead: Kind.Setup), Stage.Open)));
Check("a request says which client", Wire.ReadRequest(Wire.Write(To("a", "vip_june")))!.Contact == "vip_june");

Check("the offer explains the job", everyone.All(v => EveryOffer(Pair() with { Contact = v.Id, Amount = 5, Pay = 600 }).All(t => Has(t, "10", "1,200", "two drops", "5 each", "june", "600 extra", "30 minutes"))));
Check("and starts a new sentence", everyone.All(v => EveryOffer(Pair() with { Contact = v.Id }).All(t => t.IndexOf("it's two drops", StringComparison.OrdinalIgnoreCase) is var at && ".!?".Contains(t[at - 2]))));
Check("a stranger partner isn't called Unknown Number", !Voices.Offer(Pair() with { Partner = new Drop(Voices.Stranger.Id, "x", Kind.Real) }, Named, rng).Contains("Unknown"));
Check("details give both places", Has(Voices.Details(Pair(), "behind the diner", "by the docks"), "behind the diner", "June", "by the docks", "4pm"));
Check("Marlow stays in lowercase", new[] { Voices.Details(Pair() with { Contact = "vip_marlow" }, "The Diner", "The Docks"), Voices.Offer(Pair() with { Contact = "vip_marlow" }, Named, rng), Voices.StillWaiting("vip_marlow", "The Docks") }.All(t => t == t.ToLowerInvariant()));
Check("the partner is always someone else", Enumerable.Range(0, 2000).All(_ => Voices.Partner(rng, "vip_dez").Id != "vip_dez" && Voices.Partner(rng, Voices.Stranger.Id) != Voices.Stranger));
Check("either half can be the bad one", Share(() => Clients.Split(rng, Kind.Sting, true, true) == (Kind.Sting, Kind.Real)) is > 46 and < 54 && Share(() => Clients.Split(rng, Kind.Sting, true, true) == (Kind.Real, Kind.Sting)) is > 46 and < 54);
Check("but not a regular who hasn't bought anything yet", Enumerable.Range(0, 200).All(_ => Clients.Split(rng, Kind.Setup, false, true) == (Kind.Real, Kind.Setup) && Clients.Split(rng, Kind.Setup, true, false) == (Kind.Setup, Kind.Real)));
Check("calling it off says why, whichever half was bad", Voices.CalledOff(Pair(partner: Kind.Sting)).Contains("stand down") && Voices.Missed(Pair(partner: Kind.Setup)).Contains("easy money"));
Check("a good job is good twice", Clients.Split(rng, Kind.Real, true, true) == (Kind.Real, Kind.Real));

Check("1 in 4 orders is a job", Share(() => Clients.IsJob(rng, 2, 2)) is > 22 and < 28);
Check("never alone or at level 1", Enumerable.Range(0, 500).All(_ => !Clients.IsJob(rng, 5, 1) && !Clients.IsJob(rng, 1, 2)));
var halves = OrderMaker.Halve(new Recipe(["calm"], [], 15, 3000, 2, "weed", []));
Check("each half is enough for its price", halves is { Amount: 8, Pay: 1600 } && OrderMaker.Halve(new Recipe(["calm"], [], 10, 1000, 2, "weed", [])) is { Amount: 5, Pay: 500 });

var clock = new Nudges();
var jobOpen = SharedOrder.From(Pair() with { Deadline = 9 * Day }, Stage.Open);
var jobHalf = jobOpen with { PartnerContact = "", PartnerSpot = "", BonusUntil = 1030 };
Check("says once that the clock is running", clock.Next(jobOpen, 1000, () => false) == Nudge.None && clock.Next(jobHalf, 1001, () => false) == Nudge.Bonus && clock.Next(jobHalf, 1002, () => false) == Nudge.None);
Check("but not once it's too late", new Nudges().Next(jobHalf, 1031, () => false) == Nudge.None);
Check("job pop-ups fit", new[] { Popups.BonusClock, Popups.HalfCarried, Popups.Bonus(12500) }.All(p => p.Text.Length <= 22 && p.Title.Length <= 22));

// asking for more
(int More, int Same, int Gone) Haggle(Kind kind)
{
    int more = 0, same = 0, left = 0;
    for (int i = 0; i < 2000; i++)
    {
        var b = new OrderBook(new Random(i)); b.Offer(Make() with { Kind = kind });
        switch (b.Reply("o1", Word.More, soon))
        {
            case Answered.Raised when b.Stage == Stage.Offered && b.Current!.Pay == 600: more++; break;
            case Answered.Firm when b.Stage == Stage.Offered && b.Current!.Pay == 500: same++; break;
            case Answered.Walked when b.Stage == Stage.Done && b.NextOfferAt > 0 && b.Progress == Progress.Start: left++; break;
        }
    }
    return (more, same, left);
}
var (rMore, rSame, rGone) = Haggle(Kind.Real);
var (cMore, cSame, cGone) = Haggle(Kind.Sting);
Check("asking for more gets 20% more, the same or a goodbye", rMore + rSame + rGone == 2000 && rMore > 700 && rSame > 500 && rGone is > 250 and < 550);
Check("cops give in easily, but not always", cMore + cSame + cGone == 2000 && cMore > rMore * 1.4 && cSame > 200 && cGone > 20);
var twice = new OrderBook(new Random(3)); twice.Offer(Make(cop: true)); twice.Reply("o1", Word.More, soon);
Check("only once", twice.Reply("o1", Word.More, soon) == Answered.Ignored);
Check("you can still ask the question and say yes", twice.Reply("o1", Word.Ask, soon) == Answered.Asked && twice.Reply("o1", Word.Accept, soon) == Answered.Accepted);
Check("not after you've taken it", twice.Reply("o1", Word.More, soon) == Answered.Ignored);
Check("not after it expired", Offered().Reply(offerId, Word.More, tooLate) is Answered.TooLate or Answered.Ignored);
Check("everyone has an answer to that", everyone.All(v => new[] { Answered.Raised, Answered.Firm, Answered.Walked }.All(a => Voices.Haggled(big with { Contact = v.Id }, a) is { Length: > 3 } t && t.Contains("2,340") == (a == Answered.Raised))));
Check("Marlow haggles in lowercase", Voices.Haggled(big with { Contact = "vip_marlow" }, Answered.Raised) is var mh && mh == mh.ToLowerInvariant());

// trust
var trust = new Trust();
Check("nobody trusts you at first", trust.Pay("vip_dez", 500) == 500 && !trust.IsFriend("vip_dez"));
Check("two good deals and they pay 10% more", !trust.Served("vip_dez") && trust.Served("vip_dez") && trust.Pay("vip_dez", 500) == 550);
Check("five and it's 20%", !trust.Served("vip_dez") && !trust.Served("vip_dez") && trust.Served("vip_dez") && trust.Pay("vip_dez", 500) == 600 && !trust.Served("vip_dez"));
Check("it's only for that one", trust.Pay("vip_june", 500) == 500);
trust.LetDown("vip_dez");
Check("letting them down costs trust", trust.Pay("vip_dez", 500) == 550);
for (int i = 0; i < 9; i++) { trust.Served(Voices.Stranger.Id); trust.LetDown("vip_june"); }
Check("a stranger is never the same one twice, so there's nothing to build", trust.Pay(Voices.Stranger.Id, 500) == 500 && trust.Pay("vip_june", 500) == 500);
Check("trust is saved", new Trust(System.Text.Json.JsonSerializer.Deserialize<SaveData>(System.Text.Json.JsonSerializer.Serialize(SaveData.From(new OrderBook(new Random(1)), new(), trust)))!.Trust) is var keptTrust && keptTrust.Pay("vip_dez", 500) == 550);
Check("an older save has none", new Trust(System.Text.Json.JsonSerializer.Deserialize<SaveData>("{}")!.Trust).Pay("vip_dez", 500) == 500 && new Trust(null).Pay("vip_dez", 500) == 500);
Check("everyone says so when they trust you", everyone.All(v => Voices.Trusts(v.Id).Length > 10));

// a warning from a friend
int right = 0, wrong = 0; var friends = new Trust(); for (int i = 0; i < 3; i++) { friends.Served("vip_priya"); friends.Served("vip_dez"); }
for (int i = 0; i < 1000; i++)
{
    var r = new Random(i);
    if (friends.Warner(r, Make() with { Contact = "vip_dez", Kind = i % 2 == 0 ? Kind.Sting : Kind.Setup }) is { } w) { right++; if (w != "vip_priya") wrong += 1000; }
    if (friends.Warner(r, Make() with { Contact = "vip_june" }) != null) wrong++;
}
Check("a friend often warns you about a bad client, and is rarely wrong", right is > 500 and < 700 && wrong is > 30 and < 130);
Check("nobody warns you if nobody trusts you", Enumerable.Range(0, 200).All(i => new Trust().Warner(new Random(i), Make(cop: true)) == null));
Check("the warning doesn't say what kind of trouble", everyone.All(v => Enumerable.Range(0, 20).All(i => Voices.Warning(v.Id, new Random(i)) is { Length: > 10 } t && !t.Contains("cop", StringComparison.OrdinalIgnoreCase) && !t.Contains("rob", StringComparison.OrdinalIgnoreCase))));

// rush orders
var plain = new Recipe(["calm"], [], 10, 1000, 3, "good", []);
var fast = OrderMaker.Rush(plain);
Check("a rush order pays half as much again", fast is { Pay: 1500, Days: 1, Amount: 10 });
var rushed = new OrderBook(new Random(1)); rushed.Offer(Make(at: 600) with { Days = 1 }); rushed.Accept("o1", 700);
Check("and ends at midnight tomorrow", rushed.Current!.Deadline == 2 * Day);
Check("the text says so", everyone.All(v => EveryOffer(big with { Contact = v.Id, Days = 1 }).All(t => Has(t, "1 day", "midnight tomorrow") && !t.Contains("1 days"))) && EveryOffer(big).All(t => !t.Contains("tomorrow")));
Check("about 1 in 6 from level 2", Enumerable.Range(0, 6000).Count(i => Clients.IsRush(rngFor(i), 2)) is > 800 and < 1200 && Enumerable.Range(0, 100).All(i => !Clients.IsRush(rngFor(i), 1)));

// jobs with a bad half, and midnight
var bustedHalf = Job(partner: Kind.Sting); Give(bustedHalf, To("x", "vip_june")); bustedHalf.Reply("o1", Word.CallOff, FourPm + 60);
Check("after a bust, calling off the other half is free", bustedHalf.Progress == new Progress(3, 0) && bustedHalf.Current!.Trapped);
var bustedLate = Job(partner: Kind.Sting); Give(bustedLate, To("x", "vip_june")); bustedLate.PassTime(9 * Day);
Check("so is running out of time", bustedLate.Progress == new Progress(3, 0));
var beatenHalf = Job(partner: Kind.Setup); beatenHalf.GiveUp(FourPm); beatenHalf.Reply("o1", Word.CallOff, FourPm + 60);
Check("and after beating the robber", beatenHalf.Progress == new Progress(3, 0) && beatenHalf.Current!.Trapped);
var paidThenBeaten = Job(partner: Kind.Setup); Give(paidThenBeaten, To("x", "vip_dez")); paidThenBeaten.GiveUp(FourPm + 5);
Check("getting paid and then beating the robber counts", paidThenBeaten.Progress == new Progress(3, 1));
var overMidnight = Job(); Give(overMidnight, To("x", "vip_dez"), 1430);
Check("the 30 minutes carry on past midnight", Give(overMidnight, To("y", "vip_june"), 1450) is { Outcome: Outcome.Paid } mid && mid.Pay == 2 * overMidnight.Current!.Pay);
var lastNight = Job(); int lastMinute = lastNight.Current!.Deadline - 10; Give(lastNight, To("x", "vip_dez"), lastMinute);
Check("even on the last day", lastNight.PassTime(lastMinute + 20) == Change.None && Give(lastNight, To("y", "vip_june"), lastMinute + 20).Outcome == Outcome.Paid);
var lateYes = new OrderBook(new Random(1)); lateYes.Offer(Make(at: 17 * 60) with { Days = 1 }); lateYes.Accept("o1", Day + 60);
Check("a rush order accepted after midnight still ends when the text said", lateYes.Current!.Deadline == 2 * Day);
Check("nobody says to take your time in a rush", everyone.All(v => new[] { false, true }.All(odd => EveryOffer(big with { Contact = v.Id, Days = 1, Odd = odd }).All(t => !t.Contains("rush,", StringComparison.OrdinalIgnoreCase) && !t.Contains("your time")))));

// the rat
string[] trio = ["vip_dez", "vip_june", "vip_priya"];
Rat WithRat(string who = "vip_dez", bool suspected = true, int calm = 0, string? agent = null) => new(new RatState { Who = who, Suspected = suspected, Calm = calm, Agent = agent });
Check("no rat until two regulars have bought something", Enumerable.Range(0, 200).All(i => { var r = new Rat(); r.MaybeStart(new Random(i), 0, ["vip_dez"]); return r.Who == null; }));
Check("then there may be one, any of them", Enumerable.Range(0, 200).Select(i => { var r = new Rat(); r.MaybeStart(new Random(i), 0, trio); return r.Who; }).Distinct().Count() == 4);
var steady = WithRat(); steady.MaybeStart(new Random(1), 0, ["vip_june", "vip_priya"]);
Check("only one at a time", steady.Who == "vip_dez");

Check("a rat means more cops, a deal with them fewer", WithRat().Cops > 1 && new Rat().Cops == 1 && new Rat(new RatState { Calm = 2 }).Cops < 1);
double Stings(double cops) => Enumerable.Range(0, 4000).Count(i => Clients.Roll(new Random(i), new History(5, false), true, cops) == Kind.Sting) / 40.0;
Check("and that changes the orders", Stings(WithRat().Cops) > Stings(1) * 1.3 && Stings(0.25) < Stings(1) * 0.4);
Check("robbers don't care", Enumerable.Range(0, 4000).Count(i => Clients.Roll(new Random(i), new History(5, false), true, 0.25) == Kind.Setup) is > 450 and < 700);
Check("never so many cops that nobody's real", Enumerable.Range(0, 4000).Count(i => Clients.Roll(new Random(i), new History(5, false, 3), true, 1.5) == Kind.Real) > 600);
Check("half the deals with the rat get you followed", Share(() => WithRat().GetsTail(rng, "vip_dez")) is > 45 and < 55 && Share(() => WithRat().GetsTail(rng, "vip_june")) is > 12 and < 22);

var quiet = WithRat(suspected: false);
Check("nobody says anything at first", quiet.Gossip(rng, trio, false) == null && !quiet.Suspected);
quiet.Ordered(); quiet.Ordered();
Check("after two orders somebody does", quiet.Gossip(rng, trio, false) != null && quiet.Suspected && quiet.Gossip(rng, trio, false) == null);
Check("and after any trouble", WithRat(suspected: false).Gossip(rng, trio, true) != null && WithRat().Gossip(rng, trio, true) != null);
Check("but not when there's no rat", new Rat().Gossip(rng, trio, true) == null);
var said = Enumerable.Range(0, 3000).Select(i => WithRat().Gossip(new Random(i), trio, true)!.Value).ToList();
Check("the rat blames somebody else", said.Where(g => g.Teller == "vip_dez").ToList() is { Count: > 500 } lies && lies.All(g => g.Suspect is "vip_june" or "vip_priya"));
Check("the others are right more often than not", said.Where(g => g.Teller != "vip_dez").ToList() is var honest && honest.Count(g => g.Suspect == "vip_dez") * 100.0 / honest.Count is > 55 and < 65);
Check("nobody names themselves", said.All(g => g.Teller != g.Suspect));
Check("two regulars are enough", Enumerable.Range(0, 100).All(i => WithRat().Gossip(new Random(i), ["vip_dez", "vip_june"], true) is { } g && g.Teller != g.Suspect));

Check("no bait before anyone suspects anything", !WithRat(suspected: false).CanBait("vip_dez", trio) && !WithRat().CanBait("vip_otis", trio) && WithRat().CanBait("vip_june", trio));
var trapSet = WithRat();
Check("bait before 5pm is for tonight", trapSet.SetBait("vip_dez", "docks", 2 * Day + 16 * 60 + 59, trio) && trapSet.Bait is { From: 2 * Day + 18 * 60, Until: 2 * Day + 21 * 60 });
Check("one at a time", !trapSet.CanBait("vip_june", trio) && !trapSet.SetBait("vip_june", "docks", 2 * Day, trio));
var nextDay = WithRat(); nextDay.SetBait("vip_june", "docks", 2 * Day + 19 * 60, trio);
Check("later is for tomorrow", nextDay.Bait is { From: 3 * Day + 18 * 60 });
Check("they're only there in between", !trapSet.Waiting(2 * Day + 18 * 60 - 1) && trapSet.Waiting(2 * Day + 18 * 60) && trapSet.Waiting(2 * Day + 21 * 60 - 1) && !trapSet.Waiting(2 * Day + 21 * 60));
Check("police come only for the rat", trapSet.PoliceCome && !nextDay.PoliceCome);
Check("a quiet night ends once", nextDay.PassTime(3 * Day + 21 * 60 - 1) == null && nextDay.PassTime(9 * Day) is { Contact: "vip_june" } && nextDay.PassTime(9 * Day) == null && nextDay.Bait == null);
Check("then you can try again", nextDay.CanBait("vip_dez", trio));
var clean = WithRat(); clean.SetBait("vip_june", "docks", 0, trio);
Check("an officer walking past proves nothing about the others", !clean.Catch(20 * 60) && !clean.Caught);
Check("nor before they're there", !trapSet.Catch(2 * Day + 17 * 60));
Check("a hidden one does", trapSet.Catch(2 * Day + 20 * 60) && trapSet.Caught && trapSet.Bait == null && !trapSet.Catch(2 * Day + 20 * 60));
Check("once caught there's nobody left to bait", !trapSet.CanBait("vip_june", trio) && trapSet.Gossip(rng, trio, true) == null);
Check("and they don't order", trapSet.Away(3 * Day).SequenceEqual(["vip_dez"]));
var dropped = WithRat(); dropped.SetBait("vip_dez", "docks", 0, trio); dropped.DropBait();
Check("a wasted night can be tried again", dropped.Bait == null && dropped.CanBait("vip_dez", trio));

RatState Saved(Rat r) => System.Text.Json.JsonSerializer.Deserialize<RatState>(System.Text.Json.JsonSerializer.Serialize(r.State))!;
var agent2 = new Rat(Saved(trapSet));
Check("only a caught rat can be dealt with", WithRat().Decide(Word.Turn, 0) == null && new Rat().Decide(Word.CutOff, 0) == null);
Check("they can work for you", agent2.Decide(Word.Turn, 3 * Day) == "vip_dez" && agent2.Who == null && agent2.Cops < 1 && !agent2.Away(3 * Day).Any() && agent2.Decide(Word.Turn, 3 * Day) == null);
for (int i = 0; i < 5; i++) agent2.Ordered();
Check("for six orders", agent2.Cops < 1);
agent2.Ordered();
Check("and no longer", agent2.Cops == 1);
agent2.MaybeStart(new Random(1), 13 * Day - 1, trio);
Check("it stays quiet for ten days", agent2.Who == null);
Check("then it's often them again", Enumerable.Range(0, 1000).Select(i => { var r = new Rat(Saved(agent2)); r.MaybeStart(new Random(i), 13 * Day, trio); return r.Who; }).Where(w => w != null).ToList() is var again && again.Count(w => w == "vip_dez") * 100.0 / again.Count is > 55 and < 78);
var cut = new Rat(Saved(trapSet));
Check("or you can cut them off", cut.Decide(Word.CutOff, 3 * Day) == "vip_dez" && cut.Away(17 * Day - 1).SequenceEqual(["vip_dez"]) && !cut.Away(17 * Day).Any());
for (int i = 0; i < 3; i++) cut.Ordered();
Check("which only helps for three orders", cut.Cops == 1);
Check("someone who's gone doesn't talk", Enumerable.Range(0, 200).All(i => { var r = new Rat(Saved(cut)); r.MaybeStart(new Random(i), 14 * Day, trio); return r.Who != "vip_dez"; }));
Check("people who are away don't order", Enumerable.Range(0, 300).All(i => Voices.Pick(new Random(i), null, ["vip_dez"]).Id != "vip_dez" && Voices.Partner(new Random(i), "vip_june", ["vip_dez"]).Id != "vip_dez"));
Check("even if that's everybody", Voices.Pick(new Random(1), null, Voices.Regulars.Select(v => v.Id).ToArray()) == Voices.Stranger);

Check("an older or broken save has no rat", new Rat(System.Text.Json.JsonSerializer.Deserialize<SaveData>("{}")!.Rat).Who == null && new Rat(new RatState { Who = "nobody", Caught = true, Gone = null!, Bait = new Bait("x", null!, null!, 0, 9) }) is { Who: null, Caught: false, Bait: null });
Check("the save keeps it", SaveData.From(new OrderBook(new Random(1)), new(), null, WithRat()).Rat is { Who: "vip_dez", Suspected: true });

var sheet = new Stakeout("b1", "vip_dez", "do|cks", 100, 200, "vip_june");
Check("the other player hears about the bait", Wire.ReadStakeout(Wire.Write(sheet)) == sheet && Wire.ReadStakeout("") == null && Wire.ReadStakeout("a|b") == null);
Check("but not who it is until they're caught", Wire.Write(Stakeout.Of(WithRat())) == Wire.Write(Stakeout.Of(WithRat("vip_june"))) && Stakeout.Of(trapSet).Caught == "vip_dez");
Check("the order book ignores replies about the rat", new[] { Word.Bait, Word.Turn, Word.CutOff }.All(w => Offered().Reply(offerId, w, soon) == Answered.Ignored && new OrderBook(new Random(1)).Reply("x", w, 0) == Answered.Ignored));

Check("everyone has something to say about it", everyone.Where(v => v != Voices.Stranger).All(v => new[] { Voices.Comes(v.Id, true, "The Docks"), Voices.Comes(v.Id, false, "The Docks"), Voices.Cornered(v.Id), Voices.Decided(v.Id, Word.Turn), Voices.Decided(v.Id, Word.CutOff), Voices.CantCome(v.Id), Voices.SawYou(v.Id) }.All(t => t.Length > 8 && (v.Name != "Marlow" || t == t.ToLowerInvariant()))));
Check("they say when and where", everyone.Where(v => v != Voices.Stranger).All(v => Has(Voices.Comes(v.Id, true, "The Docks"), "tonight", "docks", "6") && Has(Voices.Comes(v.Id, false, "The Docks"), "tomorrow", "docks", "6")));
Check("the marker says who and when", Voices.BaitMarker(new("b", "vip_dez", "s", 3 * Day + 20 * 60, 0, "")).Contains("Dez, 8pm") && Voices.BaitMarker(new("b", "vip_dez", "s", 0, 0, "")).Contains("12am"));
var cutTrust = new Trust(new Dictionary<string, int> { ["vip_dez"] = 5 }); cutTrust.Forget("vip_dez");
Check("cutting someone off ends the trust", cutTrust.Pay("vip_dez", 500) == 500);
Check("gossip names the suspect", everyone.Where(v => v != Voices.Stranger).All(v => Enumerable.Range(0, 20).All(i => Has(Voices.Gossip(v.Id, "vip_otis", new Random(i)), "otis"))));
Check("rat pop-ups fit", new[] { Popups.Stakeout, Popups.InPlace("Marlow", "G"), Popups.StakeoutClose, Popups.StakeoutQuiet, Popups.StakeoutOff, Popups.CaughtRat("Marlow") }.All(p => p.Text.Length <= 22 && p.Title.Length <= 22));

// The party
Guest G(string who, string wants = "calming", int amount = 2, int pay = 100) => new(who, [wants], [], amount, pay);
Guest[] four = [G("vip_dez"), G("vip_june", "glowing"), G("vip_otis"), G("vip_priya")];
Party Invited(bool test = false, int at = 10 * 60) { var p = new Party(); p.Invite("vip_dez", "docks", four, at, test); return p; }
Party Going(int at = 10 * 60) { var p = Invited(at: at); p.Answer(Word.Cater, at); return p; }
HandoverRequest Treat(Party p, string who, string product = "calmweed", int units = 2, string? id = null) => new(id ?? Guid.NewGuid().ToString("N"), p.Id, "me", units, [product], who);
IReadOnlyCollection<string>? PartyFx(string p) => p == "calmweed" ? ["calming"] : p == "glowweed" ? ["glowing"] : null;
int eveningP = Day + 18 * 60;

Check("a party needs three regulars around", Enumerable.Range(0, 200).All(i => !new Party().Fancy(new Random(i), 0, ["vip_dez", "vip_june"])));
Check("then about one in four orders is a party", Enumerable.Range(0, 2000).Count(i => new Party().Fancy(new Random(i), 0, trio)) is > 400 and < 600);
Check("an invitation blocks another", Invited() is var twiceP && twiceP.Going && !twiceP.Invite("vip_june", "docks", four, 0, false) && twiceP.State.Host == "vip_dez" && !twiceP.Fancy(new Random(1), 99 * Day, trio));
Check("the party is the next evening until curfew", Invited(at: 3 * Day + 700).State is { From: 4 * Day + 17 * 60, Until: 4 * Day + 21 * 60 });
Check("a test party is on at once", Invited(true, 700).Open(700) && !Invited(true, 700).Open(700 + 240));
Check("you can say no", Invited() is var noP && noP.Answer(Word.Skip, 0) && !noP.Going && !noP.Answer(Word.Cater, 0));
Check("other replies do nothing", !Invited().Answer(Word.Accept, 610) && !new Party().Answer(Word.Cater, 0));
Check("it isn't open before you've said yes", !Invited().Open(eveningP) && Going().Open(eveningP) && !Going().Open(Day + 16 * 60));
Check("an invitation runs out after twelve hours", Invited() is var oldP && oldP.PassTime(22 * 60 - 1) == Ending.None && oldP.PassTime(22 * 60) == Ending.Expired && !oldP.Going && oldP.PassTime(22 * 60) == Ending.None);
Check("too late to say yes then", !Invited().Answer(Word.Cater, 22 * 60));

var nightP = Going();
Check("nobody asks before it starts", nightP.CallUp(rng, Day) == null);
var firstP = nightP.CallUp(rng, eveningP);
Check("one guest at a time", firstP != null && nightP.Up == firstP && nightP.CallUp(rng, eveningP) == null);
Check("only the one who's asking gets served", four.Where(g => g.Contact != firstP).All(g => nightP.HandOver(Treat(nightP, g.Contact), eveningP, PartyFx).Outcome == Outcome.Refused));
string Fits(string who) => who == "vip_june" ? "glowweed" : "calmweed";
Check("with the right thing", nightP.HandOver(Treat(nightP, firstP!, Fits(firstP!) == "calmweed" ? "glowweed" : "calmweed"), eveningP, PartyFx).Outcome == Outcome.Refused);
Check("and the right amount", nightP.HandOver(Treat(nightP, firstP!, Fits(firstP!), 3), eveningP, PartyFx).Outcome == Outcome.Refused);
Check("and before it's over", nightP.HandOver(Treat(nightP, firstP!, Fits(firstP!)), Day + 21 * 60, PartyFx).Outcome == Outcome.Refused);
var onceP = Treat(nightP, firstP!, Fits(firstP!), id: "same");
Check("they pay", nightP.HandOver(onceP, eveningP, PartyFx) is { Outcome: Outcome.Paid, Pay: 100, Units: 2 } && nightP.Up == null && nightP.Served == 1);
Check("asking twice pays the same once", nightP.HandOver(onceP, eveningP, PartyFx) is { Outcome: Outcome.Paid, Pay: 100 } && nightP.Served == 1);
var reloadedP = new Party(System.Text.Json.JsonSerializer.Deserialize<PartyState>(System.Text.Json.JsonSerializer.Serialize(nightP.State)));
Check("the save keeps who's been served", reloadedP.Served == 1 && reloadedP.Open(eveningP) && reloadedP.Up == null && reloadedP.State.Guests.Length == 4);
var seen4 = new List<string> { firstP! };
int lastPay = 0;
while (nightP.Going) { var up = nightP.CallUp(rng, eveningP)!; seen4.Add(up); lastPay = nightP.HandOver(Treat(nightP, up, Fits(up)), eveningP, PartyFx).Pay; }
Check("everyone gets a turn", seen4.Distinct().Count() == 4 && seen4.Count == 4);
Check("the last one brings a quarter of it all on top", lastPay == 200);
Check("the next party is at least a week away", !Enumerable.Range(0, 100).Any(i => nightP.Fancy(new Random(i), eveningP + 7 * Day - 1, trio)) && Enumerable.Range(0, 100).Any(i => nightP.Fancy(new Random(i), eveningP + 7 * Day, trio)));
Check("not showing up is noticed once", Going() is var missedP && missedP.PassTime(Day + 21 * 60 - 1) == Ending.None && missedP.PassTime(Day + 21 * 60) == Ending.NoShow && missedP.PassTime(9 * Day) == Ending.None);
Check("a few served is just over", reloadedP.PassTime(Day + 21 * 60) == Ending.Over && !reloadedP.Going);
Check("a raid ends it", Going() is var raidedP && raidedP.Raid(eveningP) && !raidedP.Going && !raidedP.Raid(eveningP));
Check("no raid before it's open", !Going().Raid(Day));
Check("a test party doesn't put off the real ones", Invited(true) is var triedP && triedP.PassTime(2 * Day) == Ending.NoShow && Enumerable.Range(0, 100).Any(i => triedP.Fancy(new Random(i), 2 * Day, trio)));
Check("a broken save has no party", new[] { null, new PartyState { Phase = Phase.On, Guests = null! }, new PartyState { Phase = (Phase)9, Id = "x", Host = "vip_dez", Spot = "s", Guests = four }, new PartyState { Phase = Phase.On, Id = "x", Host = "nobody", Spot = "s", Guests = four }, new PartyState { Phase = Phase.On, Id = "x", Host = "vip_dez", Spot = "s", Guests = [new("vip_dez", null!, null!, 1, 1)] } }.All(s => !new Party(s).Going));
Check("an old save has no party, a new one keeps it", !new Party(System.Text.Json.JsonSerializer.Deserialize<SaveData>("{}")!.Party).Going && SaveData.From(new OrderBook(new Random(1)), new(), null, null, Going()).Party is { Phase: Phase.On });
Check("after a party the next order is days away", new OrderBook(new Random(1)) is var restedP && Rested(restedP, 5 * Day) is >= 8 * Day and < 11 * Day);
int Rested(OrderBook b, int now) { b.Rest(now); return b.NextOfferAt; }

Check("how many cops come", Party.Visits(1, false) == 2 && Party.Visits(1.5, true) == 3 && Party.Visits(1.5, false) == 2 && Party.Visits(0.25, false) == 1);
var doorP = new Door(2, new Random(3), 100f);
Check("the door is quiet at first", doorP.Tick(111f, null) == Knock.None);
Check("then a cop sets off", doorP.Tick(123f, null) == Knock.Send && !doorP.Coming);
doorP.Sent(123f);
Check("he keeps coming", doorP.Coming && doorP.Tick(130f, 20f) == Knock.None);
Check("calling him out sends him away", doorP.CallOut(131f) && !doorP.Coming && !doorP.CallOut(131f) && doorP.Tick(132f, 1f) == Knock.None);
Check("another one comes later", doorP.Tick(142f, null) == Knock.None && doorP.Tick(154f, null) == Knock.Send);
doorP.Sent(154f);
Check("if he gets there it's a raid", doorP.Tick(160f, 11f) == Knock.None && doorP.Tick(161f, 9.5f) == Knock.Raid);
Check("a cop who gets lost gives up", doorP.Tick(154f + 61f, 20f) == Knock.GiveUp && !doorP.Coming);
Check("and no more than that come", doorP.Tick(9999f, null) == Knock.None);
var noCops = new Door(1, new Random(1), 0f); noCops.Tick(30f, null); noCops.Skip(30f);
Check("with no officers free it stays quiet", !noCops.Coming && noCops.Tick(9999f, null) == Knock.None);

var flyerP = SharedParty.Of(nightP = Going(), 2, "ra|id");
var sharedC = new SharedOrder("o", Stage.Offered, "vip_dez", ["calm", "glow"], ["spicy"], 5, 500, "s", 0);
Check("other mods can read what a client wants", Cards.Of(sharedC, null) is ["Dez\t5\t500\tcalm,glow\tspicy"]);
Check("a job is one recipe for both clients", Cards.Of(sharedC with { PartnerContact = "vip_june", Stage = Stage.Open }, null) is ["Dez\t10\t1000\tcalm,glow\tspicy"]);
Check("nothing to cook once it's over", Cards.Of(sharedC with { Stage = Stage.Done }, null).Length == 0 && Cards.Of(null, null).Length == 0);
Check("everyone at the party who's still waiting counts", Cards.Of(null, flyerP).Length == flyerP.Guests.Count(g => !g.Served) && Cards.Of(null, flyerP).Length > 1);
Check("the other player hears about the party", Wire.ReadParty(Wire.Write(flyerP)) is { } heardP && heardP.Id == nightP.Id && heardP.On && heardP is { Host: "vip_dez", Spot: "docks", Calls: 2, Raid: "ra|id", Up: "" } && heardP.Guests.Length == 4 && heardP.Guests[1] is { Contact: "vip_june", Amount: 2, Pay: 100, Served: false } && heardP.Guests[1].Wanted.SequenceEqual(["glowing"]));
Check("no party is fine too", Wire.ReadParty(Wire.Write(SharedParty.Of(new Party(), 0, ""))) is { On: false, Guests.Length: 0 } && Wire.ReadParty("") == null && Wire.ReadParty("a|b") == null);
nightP.CallUp(rng, eveningP);
Check("a handover looks like an order to whoever serves", SharedParty.Of(nightP, 0, "").Order() is { Stage: Stage.Open, Amount: 2, Pay: 100, Spot: "docks" } askP && askP.Contact == nightP.Up && askP.Id == nightP.Id && flyerP.Order() == null);
Check("the party replies aren't about an order", new[] { Word.Cater, Word.Skip }.All(w => Offered().Reply(offerId, w, soon) == Answered.Ignored && Wire.ReadReply(Wire.Write(new OfferReply("a", w)))?.Word == w));

Check("the invitation says it all", everyone.Where(v => v != Voices.Stranger).All(v => Voices.Invite(v.Id, false, "The Docks", four, x => x == "calming" ? "Calming" : "Glowing") is var text && Has(text, "docks", "tomorrow", "5pm", "9pm", "june", "otis", "2", "calming", "glowing") && !text.Contains('{')));
Check("a test party is tonight", Has(Voices.Invite("vip_dez", true, "The Docks", four, x => x), "now") && !Has(Voices.Invite("vip_dez", true, "The Docks", four, x => x), "tomorrow"));
Check("the place starts with a capital after a full stop", Has(Voices.Invite("vip_dez", false, "x", four, x => x), "x") && Voices.Invite("vip_dez", false, "behind the bank", four, x => x).Contains("! Behind the bank.") && Voices.Invite("vip_priya", false, "behind the bank", four, x => x).Contains(": behind the bank.") && Voices.Invite(Voices.Regulars.First(v => v.Name == "Marlow").Id, false, "behind the bank", four, x => x).Contains(". behind the bank."));
Check("everyone has party talk", everyone.Where(v => v != Voices.Stranger).All(v => new[] { Voices.PartyOn(v.Id), Voices.PartyThanks(v.Id), Voices.PartyMissed(v.Id), Voices.PartyRaided(v.Id), Voices.MyTurn(v.Id, ["calming"], x => x) }.All(t => t.Length > 8 && !t.Contains('{') && (v.Name != "Marlow" || t == t.ToLowerInvariant()))));
OrderBook Holding(bool testOrder, bool accepted) { var b = new OrderBook(new Random(1)); b.PassTime(0); b.Offer(Make(anyTime: testOrder)); if (accepted) b.Accept("o1", 600); return b; }
var (waitingTest, openTest, waitingReal, openReal) = (Holding(true, false), Holding(true, true), Holding(false, false), Holding(false, true));
int plannedT = openTest.NextOfferAt;
Check("a new test clears the last test order", waitingTest.DropTest(700) && openTest.DropTest(700) && waitingTest.Stage == Stage.Done && openTest.Stage == Stage.Done);
Check("that costs nothing and moves no real order", openTest.Progress == Progress.Start && openTest.NextOfferAt == plannedT);
Check("a real order stays", !waitingReal.DropTest(700) && !openReal.DropTest(700) && waitingReal.Stage == Stage.Offered && openReal.Stage == Stage.Open);
Check("nothing to clear", !new OrderBook(new Random(1)).DropTest(0));
var (testP, realP) = (Invited(true), Invited());
Check("a new test clears the last test party, never a real one", testP.DropTest(700) && !testP.Going && !realP.DropTest(700) && realP.Going);
Check("a test guest wants what the packages add up to", Packages.ForTest([5]) == 5 && Packages.ForTest([20, 5]) == 5 && Packages.ForTest([1, 5]) == 2 && Packages.ForTest([]) == 2);
Check("test key pop-ups fit", new[] { Popups.FinishFirst, Popups.AnswerFirst, Popups.NobodyWaiting, Popups.NobodyHiding, Popups.NoRobber, Popups.Followed, Popups.NotFollowed, Popups.CantYet, Popups.TestRat("Marlow") }.All(p => p.Text.Length <= 22 && p.Title.Length <= 22));
Check("party pop-ups fit", new[] { Popups.PartyStarted("Marlow", 20 * 60 + 15), Popups.WantsOrder("Marlow"), Popups.CopComing, Popups.CopLeft, Popups.Raid }.All(p => p.Text.Length <= 22 && p.Title.Length <= 22));
Check("a share of an order costs its share", OrderMaker.Share(new Recipe(["a"], [], 10, 500, 3, "p", []), 3) is { Amount: 3, Pay: 150 });

// The bigger party
Check("a party starts quiet", new Hype().Level is >= 20 and <= 40);
Hype Served(int n) { var h = new Hype(); for (int i = 0; i < n; i++) h.Serve(); return h; }
Check("every guest served lifts it", Served(1).Level > new Hype().Level && Served(2).Level > Served(1).Level && Served(9).Level == 100);
Check("three quick ones fill it up", !Served(2).Full && Served(3).Full);
Hype Waited(Hype h, int seconds, bool waiting = true) { for (int i = 0; i < seconds * 2; i++) h.Tick(0.5, waiting); return h; }
Check("people are patient for half a minute", Waited(Served(1), 29).Level == Served(1).Level && Waited(Served(1), 60).Level < Served(1).Level);
Check("the next one can fill it up", !Served(1).FullNext && Served(2).FullNext);
Check("nobody waiting is fine", Waited(Served(1), 300, false).Level == Served(1).Level);
Check("it never goes below nothing", Waited(new Hype(), 900).Level == 0);
Check("serving makes them patient again", Waited(Served(1), 29) is var calmH && Did(() => calmH.Serve()) && Waited(calmH, 29).Level == Served(2).Level);
bool Did(Action a) { a(); return true; }
Check("after loading it's about where it was", new Hype(2).Level == Served(2).Level);
Check("people come as it gets going, and leave when it's dull", Hype.Crowd(0, 6) == 0 && Hype.Crowd(30, 6) is 2 or 3 && Hype.Crowd(75, 6) == 6 && Enumerable.Range(0, 100).All(i => Hype.Crowd(i, 6) <= Hype.Crowd(i + 1, 6)));
Check("few dance at first, everyone at the end", Hype.Dancers(0, 10) == 0 && Hype.Dancers(30, 7) is >= 1 and <= 3 && Hype.Dancers(100, 10) == 10 && Enumerable.Range(0, 100).All(i => Hype.Dancers(i, 10) <= Hype.Dancers(i + 1, 10)));
Check("the music gets louder", Hype.Volume(0) > 0.1f && Hype.Volume(100) <= 1f && Hype.Volume(100) > 2 * Hype.Volume(0));

var crowdIds = Voices.Crowd.Select(v => v.Id).ToArray();
Check("six more people come to a party", crowdIds.Distinct().Count() == 6 && crowdIds.All(id => Voices.IsClient(id) && Voices.Get(id).Id == id && Voices.Get(id).Paid != "" && Voices.Regulars.All(r => r.Id != id && r.Name != Voices.Get(id).Name)));
Guest[] moreG = [G(crowdIds[0], pay: 150), G(crowdIds[1], pay: 250)];
Party Big() { var p = new Party(); p.Invite("vip_dez", "docks", four, 600, false, moreG); p.Answer(Word.Cater, 600); return p; }
int ServeAll(Party p, int stop, bool hot) { int last = 0; for (int i = 0; i < stop && p.Going; i++) { var up = p.CallUp(rng, eveningP)!; last = p.HandOver(Treat(p, up, Fits(up)), eveningP, PartyFx, hot).Pay; } return last; }
Check("a dull party ends once everyone's served", Big() is var dullP && ServeAll(dullP, 4, false) == 200 && !dullP.Going);
var hotP = Big();
Check("a great one doesn't: two more want to buy", ServeAll(hotP, 3, true) == 100 && !hotP.Finale && !hotP.AllServed && ServeAll(hotP, 1, true) == 200 && hotP.Going && hotP.Finale && hotP.AllServed && hotP.State.Guests.Length == 6);
Check("the last of those brings another cut", new Party(System.Text.Json.JsonSerializer.Deserialize<PartyState>(System.Text.Json.JsonSerializer.Serialize(hotP.State))) is var savedP && savedP.Finale && savedP.Open(eveningP) && ServeAll(savedP, 1, true) is 150 or 250 && ServeAll(savedP, 1, true) is 250 or 350 && !savedP.Going);
Check("not serving those is no shame", hotP.PassTime(Day + 21 * 60) == Ending.Done && !hotP.Going);
Check("without anyone extra it just ends", Going() is var plainP && ServeAll(plainP, 4, true) == 200 && !plainP.Going);
Check("the other player hears the music", Wire.ReadParty(Wire.Write(SharedParty.Of(Big(), 1, "", 60, "docks"))) is { Hype: 60, Show: "docks", Calls: 1 } && Wire.ReadParty(Wire.Write(SharedParty.Of(new Party(), 0, "", 100, "docks"))) is { On: false, Show: "docks", Hype: 100 });
Check("the crowd asks for theirs too", crowdIds.All(id => Has(Voices.MyTurn(id, ["calming"], x => "Calming"), "calming")));
Check("people chat", new[] { 0, 30, 60, 100 }.All(l => Enumerable.Range(0, 30).All(i => Voices.Chatter("vip_marlow", l, new Random(i)) is { Length: > 3 and < 60 } t && t == t.ToLowerInvariant())) && Voices.Chatter("vip_dez", 0, new Random(1)) != Voices.Chatter("vip_dez", 100, new Random(1)));
Check("and shout when the police come", Voices.Regulars.Concat(Voices.Crowd).All(v => Voices.Panic(v.Id, new Random(1)).Length > 3));
Check("the new party pop-ups fit", new[] { Popups.KeepServing, Popups.WatchForCops("G"), Popups.GettingDull, Popups.FullHype }.All(p => p.Text.Length <= 22 && p.Title.Length <= 22));

// Where people stand: x and z from the middle, in metres
var gridF = (from x in Enumerable.Range(-5, 11) from z in Enumerable.Range(-5, 11) select (x * 1.2f, z * 1.2f)).ToList();
var planF = Floor.Plan(gridF, new Random(4), 4, 6)!;
Check("everyone has a place", planF is { Guests.Count: 4, Crowd.Count: 6 });
var allF = planF.Guests.Concat(planF.Crowd).Append(planF.Speaker).ToList();
Check("nobody stands on anyone else", allF.All(a => allF.Count(b => Math.Abs(a.X - b.X) < 0.9f && Math.Abs(a.Z - b.Z) < 0.9f) == 1));
Check("the guests are in the middle, the music at the edge", planF.Guests.Max(p => MathF.Sqrt(p.X * p.X + p.Z * p.Z)) < 3.5f && MathF.Sqrt(planF.Speaker.X * planF.Speaker.X + planF.Speaker.Z * planF.Speaker.Z) > 3f);
Check("with room to spare they have room to dance", allF.All(a => allF.Count(b => a.To(b) < 1.6f) == 1));
var tightF = gridF.Where(t => Math.Abs(t.Item1) < 3.5f && Math.Abs(t.Item2) < 3.5f).ToList();
Check("in a tight place they squeeze in", Floor.Plan(tightF, new Random(4), 4, 6) is { Guests.Count: 4, Crowd.Count: 6 });
Check("a small place has no party", Floor.Plan(gridF.Take(9).ToList(), new Random(4), 4, 6) == null);

string marlowId = Voices.Regulars.First(v => v.Name == "Marlow").Id;
// 0.12: things found by reading everything again
var busyRat = new Rat(new RatState { Calm = 4, FreeAt = 20 * Day, Gone = new() { ["vip_otis"] = 15 * Day } });
busyRat.Plant("vip_dez");
Check("a test rat doesn't change the real odds or the save", busyRat.Test && busyRat.Who == "vip_dez" && busyRat.Cops < 1 && busyRat.Saved is { Who: null, Calm: 4, FreeAt: 20 * Day } && SaveData.From(new OrderBook(new Random(1)), new(), null, busyRat).Rat is { Who: null, Calm: 4 });
busyRat.Plant("vip_june");
Check("planting another keeps the real one", busyRat.Who == "vip_june" && busyRat.Saved.Calm == 4);
busyRat.SetBait("vip_june", "docks", 0, trio, true); busyRat.Catch(10);
Check("deciding about a test rat changes nothing", busyRat.Decide(Word.CutOff, 20) == "vip_june" && !busyRat.Test && busyRat.State is { Who: null, Calm: 4, FreeAt: 20 * Day } && !busyRat.Away(20).Contains("vip_june") && busyRat.Away(20).Contains("vip_otis"));
var hiddenRat = WithRat(); hiddenRat.Plant("vip_june"); hiddenRat.EndTest();
Check("ending the test brings the real rat back", hiddenRat is { Who: "vip_dez", Test: false });
Check("a rat who never bought anything came from an old test", new Rat(new RatState { Who = "vip_dez", Suspected = true, Calm = 2 }, ["vip_june"]) is { Who: null, Suspected: false, State.Calm: 2 } && new Rat(new RatState { Who = "vip_dez" }, trio).Who == "vip_dez");
var goneRat = new Rat(new RatState { Who = "vip_dez", Gone = new() { ["vip_priya"] = 14 * Day } });
Check("someone who was cut off doesn't gossip and isn't blamed", Enumerable.Range(0, 100).All(i => goneRat.Gossip(new Random(i), trio, true) is { } g && g.Teller != "vip_priya" && g.Suspect != "vip_priya"));
Check("someone who's away doesn't warn you", Enumerable.Range(0, 200).All(i => friends.Warner(new Random(i), Make(cop: true) with { Contact = "vip_dez" }, ["vip_priya"]) == null));

var badPartner = Make() with { Partner = new Drop("vip_june", "docks", Kind.Sting) };
Check("the bad client is the one who gives it away", badPartner.Speaker == "vip_june" && Make(cop: true).Speaker == "vip_dez" && Make().Speaker == "vip_dez");

var heldP = Going(); heldP.HandOver(Treat(heldP, heldP.CallUp(rng, eveningP)!, "calmweed"), eveningP, _ => ["calming", "glowing"]);
Check("a pause doesn't cost you the party", !heldP.Hold(Day + 21 * 60 - 1) && heldP.Hold(Day + 21 * 60) && heldP.State is { From: 2 * Day + 17 * 60, Until: 2 * Day + 21 * 60 } && heldP.Served == 1 && heldP.PassTime(Day + 21 * 60) == Ending.None && !heldP.Hold(Day + 21 * 60));
Check("only a party you said yes to", !Invited().Hold(3 * Day) && !Invited(true).Hold(3 * Day) && !new Party().Hold(3 * Day));
Check("everyone says it's moved", everyone.Where(v => v != Voices.Stranger).All(v => Has(Voices.PartyMoved(v.Id), "tomorrow", "5pm")));

Check("a test party says when it really ends", Popups.PartyStarted("Dez", 3 * Day + 20 * 60).Text.Contains("8pm") && Popups.PartyStarted("Dez", 3 * Day + 1215).Text.Contains("8:15pm") && Voices.PartyMarker(SharedParty.Of(Invited(true, 16 * 60), 0, ""), true).Contains("until 8pm") && Voices.PartyMarker(flyerP, false).Contains("from 5pm"));
Check("a test meetup is now, not at six", everyone.Where(v => v != Voices.Stranger).All(v => Has(Voices.Comes(v.Id, null, "The Docks"), "right now", "docks") && !Voices.Comes(v.Id, null, "The Docks").Contains('6')));
Check("Marlow never shouts", new[] { Voices.OfferExpired(marlowId), Voices.TooLate(marlowId), Voices.RobberFound(marlowId), Voices.PartyMoved(marlowId) }.All(t => t.Length > 8 && t == t.ToLowerInvariant()));
Check("nobody counts four guests", everyone.Where(v => v != Voices.Stranger).All(v => !Voices.PartyMissed(v.Id).Contains("Four")));
Parcel[] parcels = [new("ogkush", "jar", 3, 2), new("meth", "baggie", 1, 5)];
Check("product a robber took is saved", System.Text.Json.JsonSerializer.Deserialize<SaveData>(System.Text.Json.JsonSerializer.Serialize(SaveData.From(new OrderBook(new Random(1)), new(), owed: parcels)))!.Owed.SequenceEqual(parcels) && System.Text.Json.JsonSerializer.Deserialize<SaveData>("{}")!.Owed.Length == 0);
Check("nobody is called someone", new[] { Popups.CalledOut(false, 5, 5, 0, 0).Text, Popups.CalledOut(false, null, null, 9, 9).Text, Popups.Followed.Text, Popups.CalledOutBy(new CallOut("a", "Bo", false, 0, 0, 0)) }.All(t => !t.Contains("Someone")) );

StreetTests.Run(Check);
HitTests.Run(Check);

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
