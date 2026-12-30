using System;
using System.Collections.Generic;
using Ts3Fixes;

// Self-check of the frozen-lot mod guard's pure half (mods/ts3fixes/src/ModGuardCore.cs, docs/402).
// Lines starting "LINE " are log lines the runner matches against the queue regexes.
static class ModGuardTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static List<string> L(params string[] s) { return new List<string>(s); }

    static int Main()
    {
        const int V = ModGuardCore.kVanilla, C = ModGuardCore.kCancel, Fl = ModGuardCore.kFlush, T = ModGuardCore.kTombstone;
        int F = ModGuardCore.kPhF, D = ModGuardCore.kPhD, W = ModGuardCore.kPhW, N = ModGuardCore.kPhNone;
        // Phase
        Check(ModGuardCore.Phase(false, true, true) == N, "not frozen: none");
        Check(ModGuardCore.Phase(true, true, false) == F && ModGuardCore.Phase(true, true, true) == F, "F wins");
        Check(ModGuardCore.Phase(true, false, true) == D, "drop: D");
        Check(ModGuardCore.Phase(true, false, false) == W, "frozen, neither: W");
        // Act: G1 entries
        int[] g1 = { ModGuardCore.kE2, ModGuardCore.kE3, ModGuardCore.kE6, ModGuardCore.kE10, ModGuardCore.kE11 };
        foreach (int e in g1)
        {
            Check(ModGuardCore.Act(false, true, e, F, false, false) == V && ModGuardCore.Act(false, true, e, D, false, false) == V, "G1 off: vanilla E" + e);
            Check(ModGuardCore.Act(true, false, e, F, false, false) == C && ModGuardCore.Act(true, false, e, F, false, true) == C, "G1 F: cancel E" + e);
            Check(ModGuardCore.Act(true, false, e, D, false, false) == Fl && ModGuardCore.Act(true, false, e, D, false, true) == Fl, "G1 D: flush E" + e);
            Check(ModGuardCore.Act(true, true, e, W, false, false) == V && ModGuardCore.Act(true, true, e, N, false, false) == V, "G1 W / none: vanilla E" + e);
            Check(ModGuardCore.Act(true, true, e, D, true, false) == V && ModGuardCore.Act(true, true, e, F, true, false) == V, "own write: vanilla E" + e);
        }
        // Act: E5 (G2)
        int e5 = ModGuardCore.kE5;
        Check(ModGuardCore.Act(true, false, e5, D, false, false) == V, "G2 off: vanilla destroy even with G1 on");
        Check(ModGuardCore.Act(false, true, e5, F, false, false) == C, "G2 F: cancel");
        Check(ModGuardCore.Act(false, true, e5, D, false, false) == T, "G2 D NPC / no Sim: tombstone");
        Check(ModGuardCore.Act(false, true, e5, D, false, true) == Fl, "G2 D household / selected / unknown scope: flush, never a tombstone");
        Check(ModGuardCore.Act(false, true, e5, W, false, false) == V && ModGuardCore.Act(false, true, e5, N, false, true) == V, "G2 W / none: vanilla");
        Check(ModGuardCore.Act(false, true, e5, D, true, false) == V, "G2 own drop destroy: vanilla");
        // a call about the object being destroyed is part of that destroy; nothing dying, or another pair, is still guarded
        Check(ModGuardCore.Dying(7, 7, 0) && ModGuardCore.Dying(7, 7, 9), "dying: its own UnParent (E3: this, parent)");
        Check(ModGuardCore.Dying(7, 9, 7), "dying: its own inventory removal (E6: owner, item)");
        Check(!ModGuardCore.Dying(7, 8, 9) && !ModGuardCore.Dying(7, 8, 0), "dying: another object still flushes");
        Check(!ModGuardCore.Dying(0, 0, 9) && !ModGuardCore.Dying(0, 8, 0), "nothing dying: a null parent is no match");
        Check(ModGuardCore.Caller(L("Ts3Fixes.Fixes+DrPlDestroyHook.DestroyHook", "Sims3.Gameplay.Abstracts.GameObject.Destroy", "Sims3.X.Dispose", "Sims3.Y.Clean", "Sims3.Z.Run")) == "Sims3.Y.Clean", "caller: first outside frame");
        Check(ModGuardCore.Caller(L("Ts3Fixes.A.B")) == "?", "caller: none");
        Check(ModGuardCore.OwnCascade(true, true), "own cascade: noted kid under its owner's Dispose is the drop's, no tombstone");
        Check(!ModGuardCore.OwnCascade(true, false) && !ModGuardCore.OwnCascade(false, true) && !ModGuardCore.OwnCascade(false, false), "own cascade: an outside destroy (no owner Dispose, or an un-noted id) is still tombstoned");
        // names
        Check(ModGuardCore.ActName(V) == "vanilla" && ModGuardCore.ActName(C) == "cancel" && ModGuardCore.ActName(Fl) == "flush" && ModGuardCore.ActName(T) == "tombstone", "act names");
        Check(ModGuardCore.PhaseName(F) == "F" && ModGuardCore.PhaseName(D) == "D" && ModGuardCore.PhaseName(W) == "W" && ModGuardCore.PhaseName(N) == "-", "phase names");
        Check(ModGuardCore.WhoName(ModGuardCore.kWhoMod) == "mod" && ModGuardCore.WhoName(ModGuardCore.kWhoEa) == "ea" && ModGuardCore.WhoName(ModGuardCore.kWhoUnknown) == "unknown", "who names");
        Check(ModGuardCore.MarkName(32) == "arrive" && ModGuardCore.MarkName(33) == "run" && ModGuardCore.MarkName(34) == "build" && ModGuardCore.MarkName(0) == "-", "mark names");
        // creators
        Check(ModGuardCore.WhoCreator(null) == ModGuardCore.kWhoUnknown && ModGuardCore.WhoCreator("unknown") == ModGuardCore.kWhoUnknown && ModGuardCore.WhoCreator("?") == ModGuardCore.kWhoUnknown, "creator unknown");
        Check(ModGuardCore.WhoCreator("Sims3.Gameplay.Objects.Plant.Grow") == ModGuardCore.kWhoEa && ModGuardCore.WhoCreator("Ts3Fixes.Fixes.CbPageIn") == ModGuardCore.kWhoEa, "creator EA / ours");
        Check(ModGuardCore.WhoCreator("NRaas.StoryProgressionSpace.Helpers.BuyProductList.Purchase") == ModGuardCore.kWhoMod, "creator mod");
        Check(ModGuardCore.WhoCreator("Sims3Foo.Bar") == ModGuardCore.kWhoMod, "prefix needs the dot");
        // walk
        Check(ModGuardCore.WhoWalk(null) == ModGuardCore.kWhoUnknown && ModGuardCore.WhoWalk(L()) == ModGuardCore.kWhoUnknown, "walk empty");
        Check(ModGuardCore.WhoWalk(L("Sims3GameplaySystems", "ScriptCore", "Ts3Fixes", null)) == ModGuardCore.kWhoEa, "walk EA only");
        Check(ModGuardCore.WhoWalk(L("Sims3GameplaySystems", "NRaasOverwatch", "ScriptCore")) == ModGuardCore.kWhoMod, "walk mod anywhere");
        // census diff
        List<string> born = L("0000000000000001:A", "0000000000000002:B", "0000000000000003:C");
        ModGuardCore.Diff d0 = ModGuardCore.CensusDiff(L("0000000000000001:A", "0000000000000002:B", "0000000000000003:C"), born);
        Check(d0.Add == 0 && d0.Gone == 0 && d0.Base && d0.Added.Count == 0, "equal census");
        ModGuardCore.Diff d1 = ModGuardCore.CensusDiff(L("0000000000000001:A", "0000000000000003:C", "00000000000000FF:X", "00000000000000FE:Y"), born);
        Check(d1.Add == 2 && d1.Gone == 1 && d1.Added.Count == 2 && d1.Added[0] == 0xFF && d1.Added[1] == 0xFE, "adds and gones");
        ModGuardCore.Diff d2 = ModGuardCore.CensusDiff(L("0000000000000001:A", "0000000000000001:A"), L("0000000000000001:A"));
        Check(d2.Add == 1 && d2.Gone == 0, "multiset: a duplicate line is an add");
        ModGuardCore.Diff d3 = ModGuardCore.CensusDiff(L("0000000000000001:A"), null);
        Check(!d3.Base && d3.Add == 1, "no baseline");
        ModGuardCore.Diff d4 = ModGuardCore.CensusDiff(null, born);
        Check(d4.Add == 0 && d4.Gone == 0, "no census");
        ModGuardCore.Diff d5 = ModGuardCore.CensusDiff(L("fx:Effect", "0000000000000001:A", "0000000000000002:B", "0000000000000003:C"), born);
        Check(d5.Add == 1 && d5.Added.Count == 0, "a line without an id counts, no id");
        // why
        Check(ModGuardCore.Why(false, false) == "none" && ModGuardCore.Why(true, false) == "mark" && ModGuardCore.Why(false, true) == "census" && ModGuardCore.Why(true, true) == "both", "why table");
        // all-mod
        ModGuardCore.Diff m = d1; m.AddMod = 2;
        Check(ModGuardCore.AllMod(m), "all adds mod");
        m.AddMod = 1; m.AddEa = 1;
        Check(!ModGuardCore.AllMod(m), "one EA add: not all mod");
        Check(!ModGuardCore.AllMod(d0), "no adds: not all mod");
        // lines
        ulong lot = 0x7D6F001A00D62480UL;
        m.AddMod = 1; m.AddEa = 0; m.AddUnknown = 1;
        string l1 = ModGuardCore.DirtyWhyLine(lot, true, 32, m, 2);
        Check(l1 == "recloud: frozen dirty-why lot=0x7D6F001A00D62480 why=both mark=arrive base=1 census-add=2(mod=1,ea=0,unknown=1) census-gone=1 frozen-moved=2", "dirty-why line: " + l1);
        string l2 = ModGuardCore.DirtyWhyLine(lot, false, 0, d0, 0);
        Check(l2.Contains(" why=none mark=- base=1 census-add=0(") , "would-be clean line");
        string l3 = ModGuardCore.DirtyWhyLine(lot, false, 0, d3, 0);
        Check(l3.Contains(" why=census mark=- base=0 "), "no baseline: census");
        Check(ModGuardCore.DirtyWhyLine(lot, false, 0, ModGuardCore.CensusDiff(L(), null), 0).Contains(" why=census "), "no baseline, empty census: still census");
        string g1l = ModGuardCore.GuardLine(C, 2, "mod", F, lot), g2l = ModGuardCore.GuardLine(T, 5, "ea", D, lot), g3l = ModGuardCore.GuardLine(Fl, 6, "hh", D, lot);
        Check(g1l == "recloud: guard act=cancel entry=E2 by=mod phase=F lot=0x7D6F001A00D62480", "guard line: " + g1l);
        string tl = ModGuardCore.TombLine(lot, 3, 2);
        Check(tl == "recloud: guard tombstone lot=0x7D6F001A00D62480 ids=3 destroyed=2", "tomb line: " + tl);
        Console.WriteLine("LINE " + l1); Console.WriteLine("LINE " + l2); Console.WriteLine("LINE " + l3);
        Console.WriteLine("LINE " + g1l); Console.WriteLine("LINE " + g2l); Console.WriteLine("LINE " + g3l); Console.WriteLine("LINE " + tl);
        Console.WriteLine("LINE " + ModGuardCore.GuardLine(Fl, 2, "ea", D, lot)); Console.WriteLine("LINE " + ModGuardCore.GuardLine(C, 5, "unsampled", F, lot)); Console.WriteLine("LINE " + ModGuardCore.TombLine(lot, 1, 1));
        Console.WriteLine("LINE " + ModGuardCore.TargetLine(lot, 0xAB, "PuddleObject", "Sims3.Y.Clean"));
        Console.WriteLine(sFail == 0 ? "modguard core ok" : "modguard core FAIL " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
