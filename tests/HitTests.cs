using VipOrders;
using VipOrders.Core;

/// <summary>The hitman, and what this player has sold.</summary>
static class HitTests
{
    const int Day = 1440, Noon = 12 * 60, Four = 16 * 60, Nine = 21 * 60;

    public static void Run(Action<string, bool> check)
    {
        // When someone sends him
        Hit Sent(int now = Noon) { var h = new Hit(); h.Anger(new Zero(), now, Grudge.Rico); return h; }
        double share = Enumerable.Range(0, 4000).Count(i => new Hit().Anger(new Random(i * 7919), Noon, Grudge.Rico)) / 40.0;
        check("about a third of the people you cross send someone", share is > 31 and < 39);
        check("he comes the next evening", Sent() is { Going: true } s && s.State.From >= Day + Four && s.State.From < Day + 20 * 60 && s.State.Until == Day + Nine && !s.Due(Day + Four - 1) && s.Due(s.State.From) && !s.Due(Day + Nine));
        check("one at a time", !Sent().Anger(new Zero(), Noon, Grudge.Stash));
        var held = Sent();
        check("an evening he couldn't come moves to the next", !held.PassTime(Day + Nine - 1) && held.PassTime(Day + Nine) && held.Going && held.State.From >= 2 * Day + Four && held.State.Until == 2 * Day + Nine);
        held.PassTime(2 * Day + Nine);
        check("after three evenings he's not coming", held.PassTime(3 * Day + Nine) && !held.Going);
        var done = Sent();
        done.Finish(Day + Four + 30);
        check("then it's quiet for five days", !done.Going && !done.Anger(new Zero(), 6 * Day + Four + 29, Grudge.Rico) && done.Anger(new Zero(), 6 * Day + Four + 30, Grudge.Rico));
        var both = Sent();
        both.StartTest(new Random(1), Noon);
        check("a test one is due now, and never saved", both.Test && both.Due(Noon) && both.Saved.From >= Day + Four && !both.Saved.Test);
        both.Finish(Noon);
        check("the real one is still coming after a test", !both.Test && both.Going && both.State.From >= Day + Four);
        both.StartTest(new Random(1), Noon);
        both.EndTest();
        check("a dropped test leaves the real one", !both.Test && both.Going);
        check("a broken save is nobody", !new Hit(new HitState { Id = null!, From = 5 }).Going && !new Hit(new HitState { Id = "a", Why = (Grudge)99 }).Going && !new Hit(new HitState { Id = "a", Look = 77 }).Going && !new Hit(null).Going);
        check("a saved one is still coming", new Hit(Sent().Saved) is { Going: true } back && back.State == Sent().Saved with { Id = back.State.Id, Look = back.State.Look });

        // Following
        HuntStep Run(Hunt h, double seconds, float metres, bool indoors = false, bool out_ = false, bool down = false)
        {
            for (double t = 0; t < seconds; t += 0.5) if (h.Tick(0.5, metres, indoors, out_, down) is var step && step != HuntStep.None) return step;
            return HuntStep.None;
        }
        var hunt = new Hunt();
        check("he follows for half a minute, then strikes", Run(hunt, 29, 10f) == HuntStep.None && Run(hunt, 2, 10f) == HuntStep.Strike && hunt.Fighting && !hunt.Found);
        check("he only strikes from close by", Run(new Hunt(), 100, 30f) == HuntStep.None);
        check("not while you're indoors", Run(new Hunt(), 100, 5f, indoors: true) == HuntStep.None);
        var found = new Hunt();
        check("called out, he goes for it at once", found.CallOut() && found.Tick(0.5, 20f, false, false, false) == HuntStep.Strike && found.Found && !found.CallOut());
        check("too late to call him out in a fight", Struck() is var f1 && !f1.CallOut() && !f1.Found);
        check("lose him and he turns up again", new Hunt() is var lost && Run(lost, 9, 90f) == HuntStep.Lost && Run(lost, 2, 10f) == HuntStep.None);
        check("he gives up after five minutes of following", Run(new Hunt(), 299, 30f) == HuntStep.None && Run(new Hunt(), 301, 30f) == HuntStep.GaveUp);
        check("knock him out first and that's that", new Hunt().Tick(0.5, 5f, false, true, false) == HuntStep.Beaten);
        check("arrested before he strikes, he's off", new Hunt().Tick(0.5, 5f, false, false, true) == HuntStep.GaveUp);

        // The fight
        Hunt Struck() { var h = new Hunt(); Run(h, 40, 5f); return h; }
        check("knocked out, he's beaten", Struck().Tick(0.5, 2f, false, true, false) == HuntStep.Beaten);
        check("you go down, he's won", Struck().Tick(0.5, 2f, false, false, true) == HuntStep.Won);
        check("nearly out, and he takes your cash instead", Struck().Tick(0.5, 2f, false, false, false, true) == HuntStep.Robbed && new Hunt().Tick(0.5, 5f, false, false, false, true) == HuntStep.None);
        var hurt = new Hurt();
        check("he has to land a hit first", !hurt.NearlyOut(30f) && !hurt.NearlyOut(31f) && hurt.NearlyOut(20f));
        var healthy = new Hurt();
        check("nearly out is 35 health or less", !healthy.NearlyOut(100f) && !healthy.NearlyOut(36f) && healthy.NearlyOut(35f));
        var hidden = new Hunt();
        hidden.CallOut();
        check("called out while you're in a car or at home, he waits until you're out", hidden.Tick(0.5, 10f, true, false, false) == HuntStep.None && hidden.Tick(0.5, 10f, false, false, false) == HuntStep.Strike);
        var slept = Sent();
        check("sleep through his evening and he comes the evening after that", slept.PassTime(2 * Day + 7 * 60) && slept.State.From >= 2 * Day + Four && slept.State.Until == 2 * Day + Nine);
        check("cross someone after midnight and he comes that evening", Sent(Day + 60).State.Until == Day + Nine && Sent(Day + 5 * 60).State.Until == 2 * Day + Nine);
        check("no call-out key, no word about it", Voices.Regulars.All(v => Voices.HitWarning(v.Id, Grudge.Rico, 2, true, "None", "") is var t && !t.Contains("None") && !t.Contains("press", StringComparison.OrdinalIgnoreCase) && t.Length > 40) && !Popups.InPlace("June", "None").Text.Contains("None"));
        check("he can't take more than you have", SharedHit.Taken(400, 1000.9f) == 400 && SharedHit.Taken(400, 120.9f) == 120 && SharedHit.Taken(400, -5f) == 0);
        check("both down counts as beaten", Struck().Tick(0.5, 2f, false, true, true) == HuntStep.Beaten);
        check("run far enough and he gives up", Struck().Tick(0.5, 81f, false, false, false) == HuntStep.GaveUp && Struck().Tick(0.5, 70f, false, false, false) == HuntStep.None);
        check("hold out for a minute and a half and he gives up", Run(Struck(), 89, 5f) == HuntStep.None && Run(Struck(), 91, 5f) == HuntStep.GaveUp);
        check("he keeps his distance", Hunt.Step(20f) == Pace.Closer && Hunt.Step(9f) == Pace.Stay);

        // What the other player gets
        var shared = SharedHit.Of(Sent(), "vip_dez", "A", new Hunt(), "x:won", 500, "vip_june");
        check("the hitman gets across", Wire.ReadHit(Wire.Write(shared)) == shared && shared.On && !shared.Fighting && Wire.ReadHit("") == null && Wire.ReadHit("a|b") == null && Wire.ReadHit(null) == null);
        check("nobody hears of him before he's there", SharedHit.Of(Sent(), "vip_dez", "A", null, "", 0) is { On: false } quiet && Wire.ReadHit(Wire.Write(quiet)) == quiet && !Wire.Write(quiet).Contains("vip_dez"));

        // Who's told: the other player, or the one he's after when there's nobody else
        check("only the friend is told", shared.Tells("B", 2) && !shared.Tells("A", 2) && shared.Tells("A", 1));

        // Words
        string Low(string s) => s.ToLowerInvariant();
        foreach (var v in Voices.Regulars)
            foreach (var why in Enum.GetValues<Grudge>())
                foreach (int look in Enumerable.Range(0, Voices.HitLooks))
                {
                    var mine = Voices.HitWarning(v.Id, why, look, true, "G", "vip_june");
                    var theirs = Voices.HitWarning(v.Id, why, look, false, "G", "vip_june");
                    if (!(Low(mine).Contains(Low(Voices.HitLook(look))) && !mine.Contains('{') && !theirs.Contains('{') && mine != theirs && Low(theirs).Contains("friend") && theirs.Contains(v.Name == "Marlow" ? "g" : "G") && (v.Name != "Marlow" || mine == Low(mine)) && (why != Grudge.Rat || Low(mine).Contains("june"))))
                        check($"{v.Name} warns about {why}, look {look}: {mine} / {theirs}", false);
                }
        check("all looks are different", Enumerable.Range(0, Voices.HitLooks).Select(Voices.HitLook).Distinct().Count() == Voices.HitLooks && Voices.HitLooks == 3);
        (string Title, string Text)[] pops = [Popups.HitStrikes, Popups.HitStrikesFriend, Popups.HitFound, Popups.HitBeaten(12500), Popups.HitGaveUp, Popups.HitWon, Popups.HitRobbed(12500), Popups.HitRobbed(0), Popups.HitRobbedFriend, Popups.HitWonFriend, Popups.HitSoon, Popups.HitNoFriend];
        check("hitman pop-ups fit", pops.All(p => p.Title.Length is > 0 and <= 22 && p.Text.Length is > 0 and <= 22));
        foreach (var p in pops.Where(p => p.Title.Length > 22 || p.Text.Length > 22)) Console.WriteLine($"      too long: {p}");

        // Sales, for Street Bets
        VipSales.Forget();
        VipSales.Add(300); VipSales.Add(900); VipSales.Add(500);
        check("sales add up", VipSales.Total == 1700 && VipSales.Deals == 3 && VipSales.Biggest(0) == 900 && VipSales.Biggest(2) == 500 && VipSales.Biggest(3) == 0 && VipSales.Biggest(99) == 0 && VipSales.Biggest(-1) == 900);
        VipSales.Forget();
        check("and start over in another game", VipSales.Total == 0 && VipSales.Deals == 0);
    }

    sealed class Zero : Random { public override int Next(int max) => 0; public override int Next(int min, int max) => min; public override double NextDouble() => 0; }
}
