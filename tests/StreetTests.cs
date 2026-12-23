using VipOrders.Core;

/// <summary>The rival dealer and the stash.</summary>
static class StreetTests
{
    const int Day = 1440, Noon = 12 * 60, Four = 16 * 60, Nine = 21 * 60;
    static readonly string[] Two = ["vip_dez", "vip_priya"];

    public static void Run(Action<string, bool> check)
    {
        // Rival
        Rival Started(int now = Noon, bool test = false) { var r = new Rival(); r.Start("vip_priya", "vip_dez", "spot", now, test); return r; }
        check("a rival needs two regulars, and time since the last", Enumerable.Range(0, 60).Any(i => new Rival().Fancy(new Random(i), 0, Two)) && !Enumerable.Range(0, 60).Any(i => new Rival().Fancy(new Random(i), 0, ["vip_dez"]))
            && !Enumerable.Range(0, 60).Any(i => new Rival(new RivalState { FreeAt = 100 }).Fancy(new Random(i), 99, Two)) && !Enumerable.Range(0, 60).Any(i => Started().Fancy(new Random(i), 0, Two)));
        check("he sells from 4pm to 9pm, two evenings", Started() is var r && !r.Selling(Noon) && r.Selling(Four) && r.Selling(Nine - 1) && !r.Selling(Nine) && !r.Selling(Day + Noon) && r.Selling(Day + Four) && !r.Selling(Day + Nine) && !r.Selling(2 * Day + Four));
        check("late in the day he starts tomorrow", Started(20 * 60) is var late && !late.Selling(20 * 60 + 1) && late.Selling(Day + Four) && late.Selling(2 * Day + Four));
        check("a test one starts now", Started(3 * 60, true).Selling(3 * 60) && Started(3 * 60, true).Test);
        check("only one rival at a time", !Started().Start("vip_dez", "vip_priya", "other", Noon));
        check("his customer doesn't order from you", Started().Away(Noon).SequenceEqual(["vip_priya"]) && new Rival().Away(0).Length == 0);

        var scared = Started();
        check("scared off, the customer's back at once", scared.Scare(Four) == "vip_priya" && !scared.Going && scared.Away(Four).Length == 0 && !scared.Fancy(new Always0(), Four + 6 * Day, Two) && scared.Fancy(new Always0(), Four + 7 * Day, Two));
        check("nobody to scare", new Rival().Scare(0) == null);
        var slipped = Started();
        check("he gets away once and comes back the next evening", slipped.Slip(Four + 5) && !slipped.Selling(Four + 10) && slipped.Selling(Day + Four) && slipped.Away(Four + 10).Length == 1);
        check("the second time he keeps the customer", !slipped.Slip(Day + Four + 5) && !slipped.Going && slipped.Away(Day + Four + 5).SequenceEqual(["vip_priya"]));
        check("the customer comes back after six days, once", slipped.CameBack(Day + Four + 5 + 6 * Day - 1).Length == 0 && slipped.CameBack(Day + Four + 5 + 6 * Day).SequenceEqual(["vip_priya"]) && slipped.CameBack(9 * Day).Length == 0 && slipped.Away(9 * Day).Length == 0);
        var ignored = Started();
        check("ignore him and the customer's gone", ignored.PassTime(Day + Nine - 1) == null && ignored.PassTime(Day + Nine) == "vip_priya" && ignored.PassTime(Day + Nine) == null && ignored.Away(Day + Nine).Length == 1);
        var held = Started();
        check("a pause doesn't cost you the customer", !held.Hold(Day + Nine - 1) && held.Hold(Day + Nine) && held.PassTime(Day + Nine) == null && held.Selling(2 * Day + Four) && !new Rival().Hold(0) && !Started(0, true).Hold(Day));

        var both = Started();
        both.Start("vip_dez", "vip_priya", "near", Noon, true);
        check("a test one covers the real one and isn't saved", both.Test && both.Customer == "vip_dez" && both.Saved.Customer == "vip_priya");
        check("after the test the real one's still there", both.Scare(Noon) == "vip_dez" && !both.Test && both.Customer == "vip_priya");
        both.Start("vip_dez", "vip_priya", "near", Noon, true);
        both.EndTest();
        check("a dropped test leaves nothing", both.Customer == "vip_priya" && !both.Test);
        var tested = Started(Noon, true);
        check("losing a test loses nobody", tested.PassTime(Noon + 240) == "vip_priya" && tested.Away(Noon + 240).Length == 0 && tested.State.FreeAt == 0);
        check("a test that gets away is over", !Started(Noon, true).Slip(Noon + 1));
        var kept = System.Text.Json.JsonSerializer.Deserialize<SaveData>(System.Text.Json.JsonSerializer.Serialize(SaveData.From(new OrderBook(new Random(1)), new(), rival: Started(), heist: Offered())))!;
        check("the rival is saved", new Rival(kept.Rival).State is { Customer: "vip_priya", Spot: "spot", Until: Day + Nine } && new Rival(null).Going == false);
        check("a broken save has no rival", !new Rival(new RivalState { Id = "a", Customer = "nobody", Spot = "s" }).Going && !new Rival(new RivalState { Id = "a", Customer = "vip_dez", Spot = "" }).Going && new Rival(new RivalState { Lost = null! }).Away(0).Length == 0 && new Rival(new RivalState { Lost = new() { ["nobody"] = 99 } }).Away(0).Length == 0);

        // Chasing him
        int Seconds(params float[] metres) { var c = new Chase(); for (int i = 1; i < 400; i++) if (c.Tick(0.5, metres, false) == Flight.Caught) return i; return 999; }
        check("two of you corner him much faster", Seconds(3f) is > 4 and < 10 && Seconds(3f, 3f) <= Seconds(3f) / 2 && Seconds(3f, 40f) == Seconds(3f));
        check("too far away does nothing, and he gets away in the end", Seconds(9f) == 999);
        Flight After(double seconds, bool down, params float[] metres) { var c = new Chase(); var f = Flight.Going; for (double t = 0; t < seconds && f == Flight.Going; t += 0.5) f = c.Tick(0.5, metres, down); return f; }
        check("he gets away if you're far, slow or gone", After(1, false, 60f) == Flight.GotAway && After(60, false, 20f) == Flight.Going && After(90, false, 20f) == Flight.GotAway && After(1, false) == Flight.GotAway);
        check("one of you close is enough to keep up", After(10, false, 60f, 20f) == Flight.Going);
        check("knocked out counts", After(1, true, 30f) == Flight.Caught);

        // Heist
        check("a tip needs a regular, and time since the last", new Heist().Fancy(new Always0(), 0, ["vip_dez"]) && !new Heist().Fancy(new Always0(), 0, []) && !new Heist(new HeistState { NextAt = 9 }).Fancy(new Always0(), 8, Two));
        check("the stash is there from 5pm to 9pm", Accepted() is var h && !h.Open(Noon) && h.Open(17 * 60) && h.Open(Nine - 1) && !h.Open(Nine));
        check("after 2pm it's tomorrow", Accepted(15 * 60) is var l && !l.Open(17 * 60) && l.Open(Day + 17 * 60));
        check("nothing's there until you say yes", !Offered().Open(17 * 60));
        var no = Offered();
        check("you can say no", no.Answer(Word.LeaveIt, Noon + 5) && !no.Going && !no.Fancy(new Always0(), Noon + 5 * Day, Two));
        check("other words don't answer it", !Offered().Answer(Word.Cater, Noon) && !new Heist().Answer(Word.Rob, 0) && !Accepted().Answer(Word.LeaveIt, Noon));
        var expired = Offered();
        check("the tip goes stale", expired.PassTime(17 * 60, false) == HeistEnd.Expired && !expired.Going && expired.PassTime(17 * 60, false) == HeistEnd.None && !Offered().Answer(Word.Rob, 17 * 60));
        var missed = Accepted();
        check("come too late and it's moved", missed.PassTime(Nine - 1, false) == HeistEnd.None && missed.PassTime(Nine, true) == HeistEnd.None && missed.PassTime(Nine, false) == HeistEnd.TooLate && !missed.Going);
        var on = Accepted();
        check("a break-in under way goes on after 9pm", on.Open(Nine - 1) && on.PassTime(Nine + 5, true) == HeistEnd.None && on.Going);
        check("winning ends it", on.Finish(Nine + 5) && !on.Going && !on.Finish(Nine + 6) && on.State is { Jars: 6, Cash: 400 });
        var moved = Accepted();
        check("a pause moves it to the next evening", !moved.Hold(Nine - 1) && moved.Hold(Nine) && moved.Open(Day + 17 * 60) && !Offered().Hold(5 * Day));
        var tH = new Heist();
        tH.Offer("vip_dez", "spot", "ogkush", 6, 400, 3 * 60, true);
        check("a test stash is there now", tH.Open(3 * 60) && tH.DropTest(3 * 60) && !tH.Going && !tH.DropTest(0) && !Accepted().DropTest(0) && tH.State.NextAt == 0);
        check("the stash is saved", new Heist(kept.Heist).State is { Phase: Phase.Invited, Teller: "vip_dez", Product: "ogkush", Jars: 6 } && !new Heist(null).Going && !new Heist(new HeistState { Phase = Phase.On, Id = "x", Spot = "s", Teller = "nobody", Product = "p" }).Going && !new Heist(new HeistState { Phase = Phase.On, Id = "x", Spot = "s", Teller = "vip_dez", Product = "" }).Going);

        // Breaking in
        Thief At(string who, float metres, bool seen = false, bool down = false, float guard = 20f) => new(who, metres, seen, down, guard);
        double Time(params Thief[] thieves) { var b = new BreakIn(); for (int i = 1; i < 200; i++) if (b.Tick(0.5, thieves, 2) == Step.Taken) return i * 0.5; return 999; }
        check("a lookout makes it twice as fast", Time(At("A", 1f)) is > 10 and < 16 && Math.Abs(Time(At("A", 1f), At("B", 15f)) * 2 - Time(At("A", 1f))) <= 1);
        check("a lookout who's away or down is no help", Time(At("A", 1f), At("B", 60f)) == Time(At("A", 1f)) && Time(At("A", 1f), At("B", 15f, down: true)) == Time(At("A", 1f)));
        check("you have to be right next to it", Time(At("A", 4f)) == 999 && Time(At("A", 1f, down: true)) == 999);
        var glimpse = new BreakIn();
        glimpse.Tick(0.5, [At("A", 10f, seen: true)], 2);
        check("a glimpse isn't enough to raise the alarm", !glimpse.Alarmed && glimpse.Suspicion > 0 && glimpse.Tick(3, [At("A", 10f)], 2) == Step.None && glimpse.Suspicion == 0);
        var seen = new BreakIn();
        check("being watched raises it, once", Enumerable.Range(0, 4).Select(_ => seen.Tick(0.5, [At("A", 10f, seen: true)], 2)).Count(s => s == Step.Spotted) == 1 && seen.Alarmed);
        check("you can still grab it after that", Enumerable.Range(0, 40).Any(_ => seen.Tick(0.5, [At("A", 1f, seen: true)], 2) == Step.Taken) && seen.Carrier == "A");
        var hit = new BreakIn();
        check("hitting a guard raises it at once", hit.Tick(0.5, [At("A", 10f)], 1, true) == Step.Spotted && hit.Alarmed && hit.Tick(0.5, [At("A", 10f)], 1, true) == Step.None && new BreakIn().Tick(0.5, [At("A", 10f)], 0, true) == Step.None);
        var gone = new BreakIn();
        for (int i = 0; i < 4; i++) gone.Tick(0.5, [At("A", 10f, seen: true)], 2);
        check("run away empty-handed and it calms down", Enumerable.Range(0, 30).Select(_ => gone.Tick(0.5, [At("A", 80f)], 2)).Count(s => s == Step.Calm) == 1 && !gone.Alarmed);
        BreakIn Carrying() { var b = new BreakIn(); for (int i = 0; i < 60 && b.Carrier == null; i++) b.Tick(0.5, [At("A", 1f), At("B", 15f)], 2); return b; }
        check("taking it raises the alarm", Carrying() is { Carrier: "A", Alarmed: true });
        check("get far enough from the stash and the guards", Carrying().Tick(0.5, [At("A", 61f, guard: 30f)], 2) == Step.Away && Carrying().Tick(0.5, [At("A", 61f, guard: 10f)], 2) == Step.None && Carrying().Tick(0.5, [At("A", 30f, guard: 40f), At("B", 90f)], 2) == Step.None);
        check("no guards left standing is far enough", Carrying().Tick(0.5, [At("A", 5f)], 0) == Step.Away);
        check("the one with the bag goes down and it's lost", Carrying().Tick(0.5, [At("A", 30f, down: true), At("B", 30f)], 2) == Step.Lost && Carrying().Tick(0.5, [At("B", 30f)], 2) == Step.Lost && Carrying().Tick(0.5, [At("A", 30f), At("B", 30f, down: true)], 2) == Step.None);
        var longRun = Carrying();
        check("guards give up in the end", Enumerable.Range(0, 300).Any(_ => longRun.Tick(0.5, [At("A", 30f, guard: 5f)], 2) == Step.Away));
        check("a guard sees ahead, not behind, and less if you crouch", BreakIn.Sees(10f, 20f, false) && !BreakIn.Sees(10f, 90f, false) && !BreakIn.Sees(10f, 20f, true) && BreakIn.Sees(6f, 20f, true) && !BreakIn.Sees(20f, 0f, false) && BreakIn.Sees(1.5f, 170f, false) && !BreakIn.Sees(1.5f, 170f, true));

        // What the other player gets
        var sr = SharedRival.Of(Started(), true, "x:scared", 300);
        check("the rival gets across", Wire.ReadRival(Wire.Write(sr)) == sr && Wire.ReadRival("") == null && Wire.ReadRival("a|b") == null && SharedRival.Of(new Rival()) is { Going: false } e && Wire.ReadRival(Wire.Write(e)) == e);
        check("he's only there while he's selling", sr.Selling(Four) && !sr.Selling(Noon) && !sr.Selling(Nine) && !SharedRival.Of(new Rival()).Selling(Four));
        var sh = SharedHeist.Of(Accepted(), 40, true, "A", "x:won:A");
        check("the stash gets across", Wire.ReadHeist(Wire.Write(sh)) == sh && Wire.ReadHeist("") == null && SharedHeist.Of(new Heist()) is { On: false } f && Wire.ReadHeist(Wire.Write(f)) == f);
        check("the words get across", new[] { Word.Rob, Word.LeaveIt, Word.Threaten }.All(w => Wire.ReadReply(Wire.Write(new OfferReply("a#b", w))) == new OfferReply("a#b", w)));

        // Words
        string Low(string s) => s.ToLowerInvariant();
        foreach (var v in Voices.Regulars)
        {
            var other = Voices.Regulars.First(o => o.Id != v.Id);
            var tip = Voices.RivalTip(v.Id, other.Id, "behind the diner", true);
            check($"{v.Name} tells you where the rival is", Low(tip).Contains("rico") && Low(tip).Contains(Low(other.Name)) && Low(tip).Contains("behind the diner") && Low(tip).Contains("today") && Low(Voices.RivalTip(v.Id, other.Id, "x", false)).Contains("tomorrow") && Low(Voices.RivalTip(v.Id, other.Id, "x", null)).Contains("right now"));
            var offer = Voices.StashTip(v.Id, "behind the diner", true);
            check($"{v.Name} tells you about the stash", Low(offer).Contains("behind the diner") && Low(offer).Contains("5pm") && Low(offer).Contains("9pm") && !offer.Contains('{') && Low(Voices.StashTip(v.Id, "x", null)).Contains("right now"));
            string[] all = [tip, offer, Voices.RivalLeft(v.Id), Voices.RivalWon(v.Id), Voices.CameBack(v.Id), Voices.StashOn(v.Id), Voices.StashWon(v.Id), Voices.StashLost(v.Id), Voices.StashGone(v.Id)];
            check($"{v.Name} has their own words for it", all.All(t => t.Length > 5) && (v.Name != "Marlow" || all.All(t => t == Low(t))));
        }
        (string Title, string Text)[] pops = [Popups.RivalSelling, Popups.RivalRuns, Popups.RivalGuard, Popups.RivalScared(500), Popups.RivalSlipped, Popups.RivalLost("Marlow"), Popups.StashOpen, Popups.StashTake, Popups.StashSpotted, Popups.StashCalm, Popups.StashCarry, Popups.StashCover, Popups.StashAway(1200), Popups.StashLost, Popups.StashGone, Popups.GuardNear, Popups.StashFriend, Popups.StashSlow];
        check("pop-ups fit", pops.All(p => p.Title.Length <= 22 && p.Text.Length is > 0 and <= 22));
        foreach (var p in pops.Where(p => p.Title.Length > 22 || p.Text.Length > 22)) Console.WriteLine($"      too long: {p}");

        static Heist Offered(int now = Noon) { var h = new Heist(); h.Offer("vip_dez", "spot", "ogkush", 6, 400, now); return h; }
        static Heist Accepted(int now = Noon) { var h = Offered(now); h.Answer(Word.Rob, now); return h; }
    }

    sealed class Always0 : Random { public override int Next(int max) => 0; }
}
