using System;
using System.Collections.Generic;
using Ts3Fixes;
using A = Ts3Fixes.FarSceneActCore;

// Offline self-check of FarSceneActCore (farsceneact F7, farscenepacks F8 of the far-Sim liveness design 2026-12-18): row gates
// (switches, packs, ages, hours, household, stubs, off after 3 fails), the fade rule, name lists, the table's own shape, the line.
static partial class FarSceneActTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }

    static partial void Rule3Cases();   // go-live rule 3, table allow-list (Rule3Test.cs)
    static partial void ReleaseCases();   // Rodney's dance floor conditions: push shape and release (ReleaseTest.cs)

    static int Main()
    {
        // switches and packs: base rows need farsceneact; pack rows also farscenepacks and the pack
        Eq("base on", true, A.RowOn(A.PBase, true, false, false));
        Eq("base off", false, A.RowOn(A.PBase, false, true, true));
        Eq("pack on", true, A.RowOn(A.PLateNight, true, true, true));
        Eq("pack not installed", false, A.RowOn(A.PLateNight, true, true, false));
        Eq("pack switch off", false, A.RowOn(A.PLateNight, true, false, true));
        Eq("pack without the table", false, A.RowOn(A.PLateNight, false, true, true));

        // ages
        Eq("age teen in teen-up", true, A.AgeOk(A.ATeenUp, A.AT));
        Eq("age child not in teen-up", false, A.AgeOk(A.ATeenUp, A.AC));
        Eq("age unknown", false, A.AgeOk(A.AChildUp, 0));

        // hours: any, a window, a window past midnight
        Eq("any hour", true, A.HourOk(0, 0, 13.5f));
        Eq("ice cream 10", true, A.HourOk(10, 18, 10f));
        Eq("ice cream 18", false, A.HourOk(10, 18, 18f));
        Eq("ice cream 9.9", false, A.HourOk(10, 18, 9.9f));
        Eq("night 22", true, A.HourOk(20, 3, 22f));
        Eq("night 2", true, A.HourOk(20, 3, 2f));
        Eq("night 3", false, A.HourOk(20, 3, 3f));
        Eq("night 19", false, A.HourOk(20, 3, 19f));

        // Why: usable, pack, stub, unresolved, age or hour, household, off after 3 fails
        A c = new A();
        int fish = A.Find("fishing"), pic = A.Find("picnic"), ocean = A.Find("ocean"), bar = A.Find("ln-bar"), swing = A.Find("swing");
        Eq("fishing usable", null, c.Why(fish, true, false, true, A.AY, 12f, true, true, true, true));
        Eq("fishing table off", "packoff", c.Why(fish, false, true, true, A.AY, 12f, true, true, true, true));
        Eq("fishing unresolved", "unresolved", c.Why(fish, true, false, true, A.AY, 12f, true, false, true, true));
        Eq("fishing child (EA: C to E)", null, c.Why(fish, true, false, true, A.AC, 12f, true, true, true, true));
        Eq("swing adult (EA: C to E)", null, c.Why(swing, true, false, true, A.AA, 12f, true, true, true, true));
        Eq("grill child (EA: T to E)", "age-hour", c.Why(A.Find("grill"), true, false, true, A.AC, 12f, true, true, true, true));
        Eq("grill teen (EA: T to E)", null, c.Why(A.Find("grill"), true, false, true, A.AT, 12f, true, true, true, true));
        Eq("sketching teen (EA: YA to E)", "age-hour", c.Why(A.Find("uni-sketch"), true, true, true, A.AT, 12f, true, true, true, true));
        Eq("ocean stub", "stub", c.Why(ocean, true, false, true, A.AY, 12f, true, true, true, true));
        Eq("picnic no household", "nohh", c.Why(pic, true, false, true, A.AY, 12f, false, true, true, true));
        Eq("picnic household", null, c.Why(pic, true, false, true, A.AY, 12f, true, true, true, true));
        Eq("bar day", "age-hour", c.Why(bar, true, true, true, A.AY, 12f, true, true, true, true));
        Eq("bar night", null, c.Why(bar, true, true, true, A.AY, 23f, true, true, true, true));
        Eq("bar no pack", "packoff", c.Why(bar, true, true, false, A.AY, 23f, true, true, true, true));
        Eq("bar packs off", "packoff", c.Why(bar, true, false, true, A.AY, 23f, true, true, true, true));
        Eq("fail 1", false, c.Fail(fish));
        Eq("fail 2", false, c.Fail(fish));
        Eq("fail 2 still usable", null, c.Why(fish, true, false, true, A.AY, 12f, true, true, true, true));
        Eq("fail 3 off", true, c.Fail(fish));
        Eq("fail 3 off why", "off", c.Why(fish, true, false, true, A.AY, 12f, true, true, true, true));
        Eq("fail 4 not off again", false, c.Fail(fish));
        Eq("rowoff once", 1L, c.K[A.RowOff]);
        Eq("failed counted", 4L, c.K[A.Failed]);
        Eq("other row still on", null, c.Why(pic, true, false, true, A.AY, 12f, true, true, true, true));
        int snowman = A.Find("seasons-snowman");
        Eq("snowman no deep snow", "nosnow", c.Why(snowman, true, true, true, A.AC, 12f, true, true, false, true));
        Eq("snowman deep snow: still a terrain stub", "stub", c.Why(snowman, true, true, true, A.AC, 12f, true, true, true, true));
        Eq("deep snow only gates the snowman", null, c.Why(pic, true, false, true, A.AY, 12f, true, true, false, true));
        c.Show(pic);
        Eq("shown", 1, c.RowShown[pic]);

        // the dance floor goes non-autonomous (PR #3 comment 7839353615) and checks itself: lot, music, object state, ages, hours
        int dance = A.Find("ln-dancefloor"), stereo = A.Find("ln-stereo");
        A.Row df = A.kRows[dance];
        Eq("dance floor non-autonomous", false, df.Auto);
        Eq("dance floor club and music", A.WClub | A.WMusic, df.Flags & (A.WClub | A.WMusic));
        Eq("dance floor open club at night", null, c.Why(dance, true, true, true, A.AY, 23f, true, true, true, true));
        Eq("dance floor closed or residential", "nolot", c.Why(dance, true, true, true, A.AY, 23f, true, true, true, false));
        Eq("dance floor by day", "age-hour", c.Why(dance, true, true, true, A.AY, 12f, true, true, true, true));
        Eq("dance floor teen (EA: C to E)", null, c.Why(dance, true, true, true, A.AT, 23f, true, true, true, true));
        Eq("dance floor child (EA: C to E)", null, c.Why(dance, true, true, true, A.AC, 23f, true, true, true, true));
        Eq("dance floor elder", null, c.Why(dance, true, true, true, A.AE, 1f, true, true, true, true));
        Eq("dance floor no pack", "packoff", c.Why(dance, true, true, false, A.AY, 23f, true, true, true, true));
        Eq("lot rule only on club rows", null, c.Why(stereo, true, true, true, A.AY, 23f, true, true, true, false));
        Eq("lot open: community, no hours", true, A.LotOpen(true, false, false));
        Eq("lot open: community, open", true, A.LotOpen(true, true, true));
        Eq("lot open: community, closed", false, A.LotOpen(true, true, false));
        Eq("lot open: residential", false, A.LotOpen(false, false, true));
        Eq("lot open: residential with hours", false, A.LotOpen(false, true, true));
        Eq("music: stereo on", 1, A.Music(true, true));
        Eq("music: only an off stereo or a DJ", -1, A.Music(true, false));
        Eq("music: no dance object", 0, A.Music(false, false));
        Eq("floor ok", null, A.WhyObj(dance, true, false, 1));
        Eq("floor ok, music not known (EA decides)", null, A.WhyObj(dance, true, false, -1));
        Eq("floor no music", "nomusic", A.WhyObj(dance, true, false, 0));
        Eq("floor not in the world", "objstate", A.WhyObj(dance, false, false, 1));
        Eq("floor charred", "objstate", A.WhyObj(dance, true, true, 1));
        Eq("autonomous row: EA checks the object", null, A.WhyObj(stereo, false, true, 0));

        // fade: outfit, the row's own state, not routing
        Eq("fade", true, A.LooksRight(true, true, false));
        Eq("fade routing", false, A.LooksRight(true, true, true));
        Eq("fade other activity", false, A.LooksRight(true, false, false));
        Eq("fade outfit loading", false, A.LooksRight(false, true, false));

        // the row's own state (PR #3 Read 5 round 4)
        Eq("ia", true, A.Match(A.FIa, true, false, false, false, false, false));
        Eq("ia not", false, A.Match(A.FIa, false, true, true, true, true, false));
        Eq("posture", true, A.Match(A.FPosture, false, true, false, false, false, false));
        Eq("posture not", false, A.Match(A.FPosture, true, false, true, true, true, false));
        Eq("object bool", true, A.Match(A.FObj, false, false, false, true, false, false));
        Eq("object bool with the Sim", true, A.Match(A.FObjSim, false, false, false, true, false, false));
        Eq("object bool false", false, A.Match(A.FObjSim, true, true, true, false, true, false));
        Eq("posture in the row object", true, A.Match(A.FPostureIn, false, true, true, false, false, false));
        Eq("posture elsewhere", false, A.Match(A.FPostureIn, false, true, false, false, false, false));
        Eq("in the row object, other posture", false, A.Match(A.FPostureIn, true, false, true, false, false, false));
        Eq("ia on the row object", true, A.Match(A.FIaOn, true, false, true, false, false, false));
        Eq("ia on another object", false, A.Match(A.FIaOn, true, false, false, false, false, false));
        Eq("watching a performing NPC", true, A.Match(A.FWatch, true, false, false, false, true, false));
        Eq("watching after the show", false, A.Match(A.FWatch, true, false, false, false, false, false));
        Eq("watching a household performer", false, A.Match(A.FWatch, true, false, false, false, true, true));
        Eq("not watching", false, A.Match(A.FWatch, false, false, false, false, true, false));
        Eq("unknown kind", false, A.Match(99, true, true, true, true, true, false));
        Eq("part 0", "WatchPerformForTips", A.Part("WatchPerformForTips>PerformerPerformForTips", 0));
        Eq("part 1", "PerformerPerformForTips", A.Part("WatchPerformForTips>PerformerPerformForTips", 1));
        Eq("part 0 plain", "Ride", A.Part("Ride", 0));
        Eq("part 1 plain", "", A.Part("Ride", 1));
        Eq("part empty", "", A.Part("", 0));
        // round 4 rows
        Eq("see-saw: its posture", A.FPosture, A.kRows[A.Find("gen-seesaw")].FadeBy);
        Eq("see-saw posture name", "SeesawPosture", A.kRows[A.Find("gen-seesaw")].Fade);
        Eq("spring rider: Ride on the ride", A.FIaOn, A.kRows[A.Find("gen-springrider")].FadeBy);
        Eq("tree house: any posture in it", A.FPostureIn, A.kRows[A.Find("gen-treehouse")].FadeBy);
        Eq("tree house any", true, A.NameIn(A.kRows[A.Find("gen-treehouse")].Fade, "TreehousePosture"));
        Eq("sketching", "PracticeSketching", A.kRows[A.Find("uni-sketch")].Fade);
        Eq("bar stool: sitting on it", A.FPostureIn, A.kRows[A.Find("ln-barstool")].FadeBy);
        Eq("bar stool posture", "SittingPosture", A.kRows[A.Find("ln-barstool")].Fade);
        Eq("busker: watch while the show runs", A.FWatch, A.kRows[A.Find("st-busker")].FadeBy);
        Eq("snowman needs deep snow", A.WDeepSnow, A.kRows[A.Find("seasons-snowman")].Flags & A.WDeepSnow);

        // names: exact members of a '|' list
        Eq("name in", true, A.NameIn("PlayPoolAlone|PlayPool", "PlayPool"));
        Eq("name prefix", false, A.NameIn("PlayPoolAlone|PlayPool", "Play"));
        Eq("name longer", false, A.NameIn("WorkOut", "WorkOutX"));
        Eq("name empty", false, A.NameIn("", "WorkOut"));
        Eq("name star", true, A.NameIn("*", "AnyPosture"));
        Eq("name star in a list", true, A.NameIn("X|*", "AnyPosture"));
        Eq("find none", -1, A.Find("nope"));

        // start rotates over all rows
        A r = new A();
        int s0 = r.Start(), s1 = r.Start();
        Eq("start rotates", (s0 + 1) % A.kRows.Length, s1);
        for (int i = 2; i < A.kRows.Length; i++) r.Start();
        Eq("start wraps", s0, r.Start());

        // the table: names unique, the design's 9 base rows (ocean not built), object rows complete, packs and ages sane
        HashCheck();
        string[] baseRows = { "fishing", "pool", "ocean", "grill", "picnic", "chess", "reading", "workout", "swing" };
        foreach (string b in baseRows) { int i = A.Find(b); Eq("base row " + b, true, i >= 0 && A.kRows[i].Pack == A.PBase); }
        int nBase = 0;
        foreach (A.Row x in A.kRows)
        {
            if (x.Pack == A.PBase) nBase++;
            Eq(x.Name + " pack", true, Array.IndexOf(new int[] { A.PBase, A.PLateNight, A.PGen, A.PPets, A.PShow, A.PSeasons, A.PUni, A.PIsland }, x.Pack) >= 0);
            Eq(x.Name + " ages", true, x.Ages != 0 && (x.Ages & ~A.AChildUp) == 0);
            Eq(x.Name + " def", true, x.Def.StartsWith("Sims3.") && x.Def.IndexOf(' ') < 0);
            Eq(x.Name + " fade", true, x.Fade.Length > 0 && x.Fade.IndexOf(' ') < 0);
            Eq(x.Name + " object", x.Target == A.TObject, x.Obj.Length > 0);
            Eq(x.Name + " hours", true, x.From >= 0 && x.From < 24 && x.To >= 0 && x.To < 24);
            if (x.Pack == A.PGen) Eq(x.Name + " children only", A.AC, x.Ages);
            if (x.Pack == A.PLateNight && x.Name != "ln-foodtruck") Eq(x.Name + " at night", true, A.HourOk(x.From, x.To, 23f) && !A.HourOk(x.From, x.To, 12f));
        }
        Eq("base rows", baseRows.Length, nBase);
        // EA's tuning ages per row (PR #3 question 2, Rodney 2026-12-18: "Use ea"; PR #3 Read 5 base §3, part 2, rounds 3 and 4)
        string[] cu = { "fishing", "pool", "ocean", "picnic", "chess", "reading", "swing", "ln-dancefloor", "ln-stereo", "ln-dj", "ln-barstool",
            "pets-icecream", "seasons-leafpile", "seasons-rink", "seasons-snowman", "seasons-snowangel", "ip-snorkel", "ip-lounger", "ip-towel", "st-busker" };
        string[] tu = { "grill", "workout", "ln-bar", "ln-darts", "ln-foosball", "ln-foodtruck", "st-pooltable", "uni-kickybag" };
        string[] co = { "ip-sandcastle", "gen-seesaw", "gen-springrider", "gen-sandbox", "gen-treehouse" };
        foreach (string n in cu) Eq(n + " EA ages C to E", A.AChildUp, A.kRows[A.Find(n)].Ages);
        foreach (string n in tu) Eq(n + " EA ages T to E", A.ATeenUp, A.kRows[A.Find(n)].Ages);
        foreach (string n in co) Eq(n + " EA ages child only", A.AC, A.kRows[A.Find(n)].Ages);
        Eq("uni-sketch EA ages YA to E", A.AYoungUp, A.kRows[A.Find("uni-sketch")].Ages);
        Eq("every row has its EA ages", A.kRows.Length, cu.Length + tu.Length + co.Length + 1);
        foreach (A.Row x in A.kRows) Eq(x.Name + " autonomous (reads summary; the dance floor is not)", x.Name != "ln-dancefloor", x.Auto);
        foreach (A.Row x in A.kRows) if (!x.Auto) Eq(x.Name + " non-autonomous row checks lot and hours", true, (x.Flags & A.WClub) != 0 && x.From != x.To && x.Target == A.TObject);
        Eq("busker not built (a Sim target)", A.TSim, A.kRows[A.Find("st-busker")].Target);

        // counters and the line
        Eq("names", A.kK, A.kName.Length);
        A l = new A();
        Eq("line idle", "farsceneact: x live=0 asked=0 norow=0 stub=0 packoff=0 unresolved=0 placed=0 nospot=0 pushed=0 refused=0 farsimForgedPush=0 shown=0 failed=0 rowoff=0 nohh=0 errors=0 nosnow=0 nolot=0 nomusic=0 objstate=0 ended=0 cancelled=0 endhidden=0 nextauto=0 nextother=0 nextsame=0 nextnone=0 watchmax=0 cool=0", l.Line("x", 0));
        l.RowTried[fish] = 2; l.Show(fish); l.Fail(fish);
        Eq("line row", true, l.Line("x", 1).EndsWith(" fishing=1/1/2"));
        l.D[A.DNextAuto] = 3; l.CoolNote(1UL, A.Find("ln-dancefloor"), 5L);
        l.Clear();
        Eq("clear", 0L, l.K[A.Shown]);
        Eq("clear D", 0L, l.D[A.DNextAuto]);
        Eq("clear cool", 0, l.CoolCount);
        Eq("clear row", 0, l.RowShown[fish]);

        Rule3Cases();
        ReleaseCases();
        Console.WriteLine(sFail == 0 ? "farsceneact: all checks passed" : "farsceneact: " + sFail + " FAILED");
        return sFail == 0 ? 0 : 1;
    }

    static void HashCheck()
    {
        Dictionary<string, bool> seen = new Dictionary<string, bool>();
        foreach (A.Row x in A.kRows) { Eq("unique " + x.Name, false, seen.ContainsKey(x.Name)); seen[x.Name] = true; }
    }
}
