using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of LivenessCore (docs/1002 §3, §6.1): floor target and need, budget, pick order, pending prune,
// visit draw / minute / wake window / 3-day gate, party host rule, idle rule, club ids, reset, log line.
static class LivenessTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }

    static int Main()
    {
        // Target: tunable capped by EA's world-wide demand (ceil); off or no demand = 0
        Eq("floor cooldown", "True True False False", LivenessCore.Cooling(100, 100, 2400) + " " + LivenessCore.Cooling(199, 100, 2400) + " " + LivenessCore.Cooling(200, 100, 2400) + " " + LivenessCore.Cooling(50, 100, 2400));   // one sim hour; a clock that went back never blocks
        Eq("target off", 0, LivenessCore.Target(0, 20f));
        Eq("target neg", 0, LivenessCore.Target(-1, 20f));
        Eq("target no ea", 0, LivenessCore.Target(8, 0f));
        Eq("target ea neg", 0, LivenessCore.Target(8, -2f));
        Eq("target floor", 8, LivenessCore.Target(8, 20f));
        Eq("target ea cap", 3, LivenessCore.Target(8, 2.2f));
        Eq("target ea equal", 8, LivenessCore.Target(8, 8f));
        Eq("target ea small", 1, LivenessCore.Target(8, 0.1f));

        // Need: target - live - pending, never negative
        LivenessCore c = new LivenessCore();
        Eq("need", 5, c.Need(3, 8));
        Eq("need met", 0, c.Need(8, 8));
        Eq("need over", 0, c.Need(9, 8));

        // Short (far-park-crowd-1213): a venue in view that misses Sims makes the floor short, whatever the radius count says
        Eq("short venue in view", 8, c.Short(9, 8, 8));       // 9 live in the radius, target 8, the venue wants 10 and has 2
        Eq("short venue not in view", 0, c.Short(9, 8, 0));
        Eq("short radius only", 5, c.Short(3, 8, 0));
        Eq("short larger of both", 5, c.Short(3, 8, 2));
        Eq("short venue full", 0, c.Short(9, 8, -3));
        Eq("short floor off", 0, c.Short(0, 0, 8));           // kFarSimFloorCount 0 or no EA demand: the floor stays off

        c.Woke(1, 100); c.Woke(2, 100);
        Eq("need pending", 3, c.Need(3, 8));
        Eq("need pending exact", 0, c.Need(6, 8));
        Eq("short venue pending", 6, c.Short(9, 8, 8));      // the two woken Sims on their way count against the venue gap
        Eq("short venue pending met", 0, c.Short(9, 8, 2));
        Eq("pending count", 2, c.Pending);
        Eq("is pending", true, c.IsPending(1));
        Eq("not pending", false, c.IsPending(3));

        // IsArrived (far-park-crowd-1213): a Sim woken for a venue stays pending while it is only near the viewers
        Eq("arrived gone", true, LivenessCore.IsArrived(true, false, true, false));
        Eq("arrived radius near", true, LivenessCore.IsArrived(false, true, false, false));
        Eq("arrived radius far", false, LivenessCore.IsArrived(false, false, false, true));
        Eq("arrived venue near only", false, LivenessCore.IsArrived(false, true, true, false));
        Eq("arrived venue settled", true, LivenessCore.IsArrived(false, false, true, true));

        // Prune: timed out (>= max) or arrived
        c.Woke(3, 150);
        Eq("prune none", 0, c.Prune(199, 100, delegate(ulong id) { return false; }));
        Eq("prune timeout", 2, c.Prune(200, 100, delegate(ulong id) { return false; }));
        Eq("prune left", true, c.IsPending(3) && !c.IsPending(1) && !c.IsPending(2));
        Eq("prune arrived", 1, c.Prune(201, 100, delegate(ulong id) { return id == 3; }));
        Eq("prune empty", 0, c.Pending);

        // Budget: one wake per 3 frames
        Eq("budget fresh", true, c.BudgetOk(0));
        c.Spent(10);
        Eq("budget same", false, c.BudgetOk(10));
        Eq("budget +2", false, c.BudgetOk(12));
        Eq("budget +3", true, c.BudgetOk(13));

        // Order: kind (venue, T4, T3), then nearest, then id
        List<LivenessCore.Cand> l = new List<LivenessCore.Cand>();
        l.Add(new LivenessCore.Cand(9, LivenessCore.CT3, 10));
        l.Add(new LivenessCore.Cand(8, LivenessCore.CT4, 500));
        l.Add(new LivenessCore.Cand(7, LivenessCore.CT4, 300));
        l.Add(new LivenessCore.Cand(6, LivenessCore.CVenue, 900));
        l.Add(new LivenessCore.Cand(5, LivenessCore.CT4, 300));
        List<LivenessCore.Cand> o = LivenessCore.Order(l);
        Eq("order n", 5, o.Count);
        Eq("order 0", 6UL, o[0].Id);
        Eq("order 1", 5UL, o[1].Id);
        Eq("order 2", 7UL, o[2].Id);
        Eq("order 3", 8UL, o[3].Id);
        Eq("order 4", 9UL, o[4].Id);
        Eq("order copy", 9UL, l[0].Id);
        List<LivenessCore.Cand> tie = new List<LivenessCore.Cand>();
        for (int i = 40; i > 0; i--) tie.Add(new LivenessCore.Cand((ulong)((i * 17) % 41), LivenessCore.CT4, 100));
        o = LivenessCore.Order(tie);
        bool asc = true;
        for (int i = 1; i < o.Count; i++) if (o[i - 1].Id > o[i].Id) asc = false;
        Eq("order tie by id", true, asc);

        // Visit draw: one per record and day
        Eq("draw first", true, c.DrawDue(1, 4));
        Eq("draw same day", false, c.DrawDue(1, 4));
        Eq("draw next day", true, c.DrawDue(1, 5));
        Eq("draw other", true, c.DrawDue(2, 5));
        Eq("hit 0 pm", false, LivenessCore.VisitHit(0, 0));
        Eq("hit neg pm", false, LivenessCore.VisitHit(0, -5));
        Eq("hit low", true, LivenessCore.VisitHit(332, 333));
        Eq("hit edge", false, LivenessCore.VisitHit(333, 333));
        Eq("hit wrap", true, LivenessCore.VisitHit(1332, 333));
        Eq("hit full", true, LivenessCore.VisitHit(999, 1000));
        Eq("minute 0", 300, LivenessCore.VisitMinute(0));
        Eq("minute last", 1319, LivenessCore.VisitMinute(1019));
        Eq("minute wrap", 300, LivenessCore.VisitMinute(1020));
        Eq("wake before", false, LivenessCore.WakeNow(539, 600, 60));
        Eq("wake lead", true, LivenessCore.WakeNow(540, 600, 60));
        Eq("wake mid", true, LivenessCore.WakeNow(599, 600, 60));
        Eq("wake past", false, LivenessCore.WakeNow(600, 600, 60));

        // 3-day gate per visitor
        Eq("visitor new", true, c.VisitorOk(1, 1000, 100));
        c.Visited(1, 1000);
        Eq("visitor 2 days", false, c.VisitorOk(1, 1299, 100));
        Eq("visitor 3 days", true, c.VisitorOk(1, 1300, 100));
        Eq("visitor other", true, c.VisitorOk(2, 1000, 100));

        // Plan
        int m;
        Eq("plan none", false, c.Planned(1, out m));
        c.Plan(1, 700);
        Eq("plan set", true, c.Planned(1, out m) && m == 700);
        c.Unplan(1);
        Eq("plan gone", false, c.Planned(1, out m));

        // G3 host: held, no Sim, not player, unseen, budget
        Eq("host ok", true, LivenessCore.HostWake(true, false, false, true, true));
        Eq("host not held", false, LivenessCore.HostWake(false, false, false, true, true));
        Eq("host has sim", false, LivenessCore.HostWake(true, true, false, true, true));
        Eq("host player", false, LivenessCore.HostWake(true, false, true, true, true));
        Eq("host seen", false, LivenessCore.HostWake(true, false, false, false, true));
        Eq("host budget", false, LivenessCore.HostWake(true, false, false, true, false));

        // G3 hosts put back after EA's RemoveInvalidHosts
        Eq("back ok", true, LivenessCore.HostBack(true, false, false, true, false, -1, 0, 0));
        Eq("back cannot wake", false, LivenessCore.HostBack(false, false, false, true, false, -1, 0, 0));
        Eq("back player", false, LivenessCore.HostBack(true, true, false, true, false, -1, 0, 0));
        Eq("back role or service", false, LivenessCore.HostBack(true, false, true, true, false, -1, 0, 0));
        Eq("back EA test", false, LivenessCore.HostBack(true, false, false, false, false, -1, 0, 0));
        Eq("back pool", true, LivenessCore.HostBack(true, false, false, true, true, 1, 0, 0));
        Eq("back no pool", false, LivenessCore.HostBack(true, false, false, true, true, 0, 0, 0));
        Eq("back pool not known", false, LivenessCore.HostBack(true, false, false, true, true, -1, 0, 0));
        Eq("back forced celebrity", true, LivenessCore.HostBack(true, false, false, true, false, -1, 3, 3));
        Eq("back forced too high", false, LivenessCore.HostBack(true, false, false, true, false, -1, 4, 3));
        Eq("back forced no celebrity", false, LivenessCore.HostBack(true, false, false, true, false, -1, 0, 3));

        // Idle: at home or venue only
        Eq("idle home", true, LivenessCore.Idle(true, false));
        Eq("idle venue", true, LivenessCore.Idle(false, true));
        Eq("idle busy", false, LivenessCore.Idle(false, false));

        // IdleEa (T4 record, no far-model row): every condition must hold
        Eq("idleEa all ok", true, LivenessCore.IdleEa(true, true, false, false, false));
        Eq("idleEa off home", false, LivenessCore.IdleEa(false, true, false, false, false));
        Eq("idleEa child", false, LivenessCore.IdleEa(true, false, false, false, false));
        Eq("idleEa role", false, LivenessCore.IdleEa(true, true, true, false, false));
        Eq("idleEa job", false, LivenessCore.IdleEa(true, true, false, true, false));
        Eq("idleEa school", false, LivenessCore.IdleEa(true, true, false, false, true));
        // ShiftBusy: only with a schedule and the window open
        Eq("shift none", false, LivenessCore.ShiftBusy(false, 9f, 8f, true));
        Eq("shift open", true, LivenessCore.ShiftBusy(true, 9f, 8f, true));
        Eq("shift closed", false, LivenessCore.ShiftBusy(true, 9f, 8f, false));
        Eq("shift no start", false, LivenessCore.ShiftBusy(true, -1f, 8f, true));
        Eq("shift start 0", true, LivenessCore.ShiftBusy(true, 0f, 8f, true));
        Eq("shift no length", false, LivenessCore.ShiftBusy(true, 9f, -1f, true));
        Eq("shift length 0", false, LivenessCore.ShiftBusy(true, 9f, 0f, true));

        // G5 club ids: 0 ignored, duplicates once, replaced on each scan
        c.SetClub(new ulong[] { 0, 11, 12, 11 });
        Eq("club count", 2, c.ClubCount);
        Eq("club K", 2L, c.K[LivenessCore.CIds]);
        Eq("club keep", true, c.ClubKeep(11));
        Eq("club zero", false, c.ClubKeep(0));
        Eq("club other", false, c.ClubKeep(13));
        c.SetClub(new ulong[] { 13 });
        Eq("club replaced", false, c.ClubKeep(11));
        Eq("club new", true, c.ClubKeep(13));

        // Clear: every table and the budget, counters kept
        c.Woke(4, 1); c.Plan(4, 600); c.Spent(50);
        c.K[LivenessCore.Errors] = 2;
        c.Clear();
        Eq("clear pending", 0, c.Pending);
        Eq("clear plan", false, c.Planned(4, out m));
        Eq("clear club", 0, c.ClubCount);
        Eq("clear visited", true, c.VisitorOk(1, 1001, 100));
        Eq("clear drawn", true, c.DrawDue(1, 5));
        Eq("clear budget", true, c.BudgetOk(50));
        Eq("clear K kept", 2L, c.K[LivenessCore.Errors]);

        // Line: every name once, pending at the end
        c.Woke(5, 1);
        string line = c.Line("hour");
        Eq("line head", true, line.StartsWith("liveness hour: checks 0 "));
        Eq("line errors", true, line.Contains(" errors 2 player 0"));
        Eq("line pending", true, line.EndsWith(" pending 1"));
        Eq("names", LivenessCore.kK, LivenessCore.kName.Length);
        // the literal format keeps kName's order: "name value" pairs in slot order
        for (int i = 0; i < LivenessCore.kK; i++) c.K[i] = 10 + i;   // distinct values: a swapped slot shows
        string line2 = c.Line("hour");
        string[] w = line2.Substring(line2.IndexOf(':') + 2).Split(' ');
        bool order = w.Length == 2 * LivenessCore.kK + 2;
        for (int i = 0; order && i < LivenessCore.kK; i++) order = w[2 * i] == LivenessCore.kName[i] && w[2 * i + 1] == c.K[i].ToString();
        Eq("line order", true, order);

        // farsimaway (return-table F2): who may be brought, where, how often
        Eq("away may", true, LivenessCore.AwayMay(true, false, false, false, true, true, false));
        Eq("away switch off", false, LivenessCore.AwayMay(false, false, false, false, true, true, false));
        Eq("away held (pause, save)", false, LivenessCore.AwayMay(true, true, false, false, true, true, false));
        Eq("away household / unknown scope", false, LivenessCore.AwayMay(true, false, true, false, true, true, false));
        Eq("away has a body", false, LivenessCore.AwayMay(true, false, false, true, true, true, false));
        Eq("away placeholder record", false, LivenessCore.AwayMay(true, false, false, false, false, true, false));
        Eq("away crowd rule refuses", false, LivenessCore.AwayMay(true, false, false, false, true, false, false));
        Eq("away already on its way", false, LivenessCore.AwayMay(true, false, false, false, true, true, true));
        Eq("away make", true, LivenessCore.AwayMake(true, true, true, true));
        Eq("away make refused", false, LivenessCore.AwayMake(false, true, true, true));
        Eq("away make no spot", false, LivenessCore.AwayMake(true, false, true, true));
        Eq("away make in view", false, LivenessCore.AwayMake(true, true, false, true));
        Eq("away make no budget", false, LivenessCore.AwayMake(true, true, true, false));
        LivenessCore a = new LivenessCore();
        Eq("away first list", true, a.AwayDue(5000000));
        Eq("away same second", false, a.AwayDue(5999999));
        Eq("away same second free", false, a.AwayFree(5999999));
        Eq("away next second", true, a.AwayFree(6000000));
        Eq("away free does not stamp", true, a.AwayDue(6000000));
        Eq("away stamped", false, a.AwayDue(6500000));
        a.Clear();
        Eq("away clear", true, a.AwayDue(6500001));
        Eq("away hosts 0", true, LivenessCore.AwayHostMore(0));
        Eq("away hosts 1", true, LivenessCore.AwayHostMore(LivenessCore.kAwayHosts - 1));
        Eq("away hosts cap", false, LivenessCore.AwayHostMore(LivenessCore.kAwayHosts));
        List<LivenessCore.Cand> ao = new List<LivenessCore.Cand>();
        ao.Add(new LivenessCore.Cand(1, LivenessCore.CT3, 1));
        ao.Add(new LivenessCore.Cand(2, LivenessCore.CAway, 900));
        ao.Add(new LivenessCore.Cand(3, LivenessCore.CT4, 950));
        ao = LivenessCore.Order(ao);
        Eq("away after T4, before parked", true, ao[0].Id == 3 && ao[1].Id == 2 && ao[2].Id == 1);
        a.A[LivenessCore.AVenue] = 2; a.A[LivenessCore.APaged] = 1; a.K[LivenessCore.Player] = 3;
        Eq("away line", "liveaway: state on=1 lists=0 venue=2 visit=0 host=0 nospot=0 failed=0 paged=1 player=3", a.AwayLine(true));
        Eq("away names", LivenessCore.kA, LivenessCore.kAName.Length);
        Eq("away name of a bring", true, LivenessCore.kAName[LivenessCore.AVenue] == "venue" && LivenessCore.kAName[LivenessCore.AVisit] == "visit" && LivenessCore.kAName[LivenessCore.AHost] == "host");

        // force ops (gapb-liveness repro): only a held NPC record of known scope outside the household is armed
        Eq("force npc", true, LivenessCore.ForceMay(true, false, false, false, true));
        Eq("force household refused", false, LivenessCore.ForceMay(true, false, true, false, true));
        Eq("force selected refused", false, LivenessCore.ForceMay(true, false, false, true, true));
        Eq("force unknown scope refused", false, LivenessCore.ForceMay(true, false, false, false, false));
        Eq("force not held refused", false, LivenessCore.ForceMay(false, false, false, false, true));
        Eq("force has a Sim refused", false, LivenessCore.ForceMay(true, true, false, false, true));

        Console.WriteLine(sFail == 0 ? "liveness selftest: PASS" : "liveness selftest: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}
