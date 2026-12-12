using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of WishM7CensusCore (docs/924 M7 census, log only). Called from WishEngineTest.Main.
static class WishM7CensusTest
{
    static WishM7CensusCore.Row R(int mgr, bool vis, ulong trig, uint prim, string subj, ulong tree, string name)
    {
        WishM7CensusCore.Row r = new WishM7CensusCore.Row();
        r.Mgr = mgr; r.Visible = vis; r.Trigger = trig; r.Prim = prim; r.Subject = subj; r.Tree = tree; r.Name = name;
        return r;
    }

    public static void Run(Action<bool, string> check)
    {
        const ulong Glue = 99;
        List<WishM7CensusCore.Row> rows = new List<WishM7CensusCore.Row>();
        rows.Add(R(1, true, 5, 10, "", 100, "Learn"));     // same wish in two trees, Sim 1
        rows.Add(R(1, true, 5, 10, "", 200, "Learn"));
        rows.Add(R(1, true, 5, 10, "", 200, "Learn"));     // and twice in one tree
        rows.Add(R(2, true, 5, 10, "", 100, "Learn"));     // another Sim: not a copy
        rows.Add(R(1, true, 5, 10, "S:7", 100, "Learn"));  // another subject: not a copy
        rows.Add(R(1, false, 6, 20, "", 100, "Woke"));     // hidden, same check twice
        rows.Add(R(1, false, 6, 20, "", 300, "Woke"));
        rows.Add(R(1, false, Glue, 30, "", 100, "Next"));  // glue
        WishM7CensusCore.Row t = R(1, false, 0, 40, "", 100, "Timer"); t.Timer = true; rows.Add(t);
        WishM7CensusCore.Row s = R(1, false, 6, 20, "", 400, "Woke"); s.Sleeping = true; rows.Add(s);  // sleeping: no listener
        WishM7CensusCore.Row p = R(2, true, 7, 50, "S:8", 100, "Skill"); p.PotentialStart = true; rows.Add(p);

        WishM7CensusCore.Result r = WishM7CensusCore.Tally(rows, Glue);
        check(r.Managers == 2 && r.Nodes == 11 && r.Visible == 6 && r.Hidden == 5, "m7 census: totals");
        check(r.Timers == 1 && r.Glue == 1 && r.Sleeping == 1 && r.PotentialStart == 1, "m7 census: timers, glue, sleeping, start");
        check(r.IdentityNodes == 3 && r.IdentityExtra == 2 && r.IdentityExtraOtherTree == 1, "m7 census: copies of one wish per Sim (3 nodes, 2 extra, 1 from another tree)");
        check(r.SharedExtra == 1, "m7 census: a hidden check repeated once; the sleeping copy not counted");
        check(r.Listening == 9 && r.Pairs == 5, "m7 census: listening nodes and (Sim, event) pairs");
        string f = WishM7CensusCore.Format(r, 3);
        check(f.Contains("Learn x3;") && f.Contains("Woke x1;") && f.Contains("glue Next x1;") && f.Contains("timer Timer x1;"), "m7 census: top lists");
    }
}
