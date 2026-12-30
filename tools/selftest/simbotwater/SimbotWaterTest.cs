using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of SimbotWaterCore (mods/ts3fixes/src/SimbotWater.cs, docs/2025): the household gate, the forced
// trait rule, the cursed-sleep branch test, the water gate and the mermaid rule.
static class SimbotWaterTest
{
    static int sFail, sRun;
    const int V = SimbotWaterCore.kVisible, C = SimbotWaterCore.kConflicts;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Same(List<ulong> a, params ulong[] b)
    {
        if (a == null || a.Count != b.Length) return false;
        for (int i = 0; i < b.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static List<ulong> Room(ulong[] g, int[] f, bool has, bool capApplies, int cap, ulong[] prefer, ulong[] keep)
    {
        return SimbotWaterCore.Room(g, f, has, capApplies, cap, prefer, keep);
    }

    static int Main()
    {
        // household gate
        Check(SimbotWaterCore.Applies(true, false, false), "base switch: a townie");
        Check(!SimbotWaterCore.Applies(true, false, true), "base switch alone: never a household Sim");
        Check(SimbotWaterCore.Applies(true, true, true), "both switches: a household Sim");
        Check(!SimbotWaterCore.Applies(false, true, true) && !SimbotWaterCore.Applies(false, true, false), "the hh switch alone does nothing");

        // forced trait rule. Traits 10..50, hidden 90, reward 91.
        ulong[] five = { 30, 10, 50, 20, 40 };
        int[] vis5 = { V, V, V, V, V };
        Check(Same(Room(five, vis5, true, true, 5, null, null)), "the Sim has the trait: nothing");
        Check(Same(Room(new ulong[] { 10, 20 }, new int[] { V, V }, false, true, 5, null, null)), "room and no conflict: nothing to remove");
        Check(Same(Room(five, vis5, false, true, 5, null, null), 10), "at the cap, no conflict: the lowest guid goes");
        Check(Same(Room(five, vis5, false, true, 5, null, null), 10) && Same(Room(new ulong[] { 40, 20, 50, 10, 30 }, vis5, false, true, 5, null, null), 10),
            "the pick does not depend on the order of the list");
        Check(Same(Room(five, vis5, false, true, 5, new ulong[] { 99, 50 }, null), 50), "the site's own name comes first");
        Check(Same(Room(five, vis5, false, true, 5, null, new ulong[] { 10 }), 20), "a kept trait is never the pick");
        Check(Same(Room(five, vis5, false, true, 5, new ulong[] { 10 }, new ulong[] { 10 }), 20), "keep wins over prefer");
        // SimBot: Loves To Swim (20) conflicts with Hydrophobic, Brave (10) is kept
        Check(Same(Room(five, new int[] { V, V, V, V | C, V }, false, true, 5, null, new ulong[] { 10 }), 20), "the conflicting trait goes and frees the slot: one removal");
        // Brave against Coward (30) and Loser (40): both conflict
        Check(Same(Room(five, new int[] { V | C, V, V, V, V | C }, false, true, 5, null, null), 30, 40), "every conflicting trait goes, no third removal");
        Check(Same(Room(new ulong[] { 10, 20, 30 }, new int[] { V, V | C, V }, false, true, 5, null, null), 20), "a conflict below the cap still goes");
        // hidden and reward traits
        ulong[] mixed = { 90, 10, 91, 20, 30, 40, 50 };
        int[] mixedF = { 0, V, 0, V, V, V, V };
        Check(Same(Room(mixed, mixedF, false, true, 5, null, null), 10), "hidden (90) and reward (91) traits are never the pick");
        Check(Room(new ulong[] { 90, 10 }, new int[] { C, V }, false, true, 5, null, null) == null, "a conflicting hidden or reward trait is kept: the trait cannot land");
        Check(Room(new ulong[] { 90, 91 }, new int[] { 0, 0 }, false, true, 0, null, null) == null, "at the cap with no visible trait to give up: cannot land");
        Check(Room(five, vis5, false, true, 5, null, new ulong[] { 10, 20, 30, 40, 50 }) == null, "every visible trait kept: cannot land");
        Check(Room(new ulong[] { 10, 20, 30, 40, 50, 60 }, new int[] { V, V, V, V, V, V }, false, true, 5, null, null) == null, "a Sim over its cap: one removal would not be enough, nothing is removed");
        Check(Same(Room(new ulong[] { 10, 20, 30, 40, 50, 60 }, new int[] { V, V | C, V, V, V, V }, false, true, 5, null, null), 20, 10), "a conflict and still at the cap: the conflict, then one more");
        // no cap: pets, hidden and reward forced traits
        ulong[] six = { 10, 20, 30, 40, 50, 60 };
        Check(Same(Room(mixed, mixedF, false, true, 5, new ulong[] { 90 }, null), 10), "a hidden trait is never picked through prefer");
        Check(Same(Room(six, new int[] { V, V | C, V, V, V, V }, false, true, 5, new ulong[] { 20 }, null), 20, 10), "a preferred conflict is removed once");
        Check(Same(Room(six, new int[] { V | C, V, V, V, V, V }, false, true, 5, null, null), 10, 20), "a removed conflict is not the fallback pick");
        Check(Same(Room(five, vis5, false, false, 5, null, null)), "no cap for this trait or Sim: nothing to remove");
        Check(Same(Room(five, new int[] { V, V | C, V, V, V }, false, false, 5, null, null), 10), "no cap, a conflict: only the conflict");
        Check(Same(Room(null, null, false, true, 5, null, null)), "no trait list: nothing");
        Check(SimbotWaterCore.HiddenFlag(true) && !SimbotWaterCore.HiddenFlag(false), "the hidden flag follows the CAS group (Hydrophobic and AntiTV are visible)");

        // cursed sarcophagus: which branch of EA's method ran
        Check(SimbotWaterCore.EvilBranchRan(false, true, true), "Evil added for a random trait");
        Check(SimbotWaterCore.EvilBranchRan(false, false, true), "a trait removed and Evil refused (at the cap, a hidden trait was picked)");
        Check(SimbotWaterCore.EvilBranchRan(false, true, false), "Evil added, nothing lost");
        Check(!SimbotWaterCore.EvilBranchRan(false, false, false), "no change: the Sim became a mummy, or the sleep was too short");
        Check(!SimbotWaterCore.EvilBranchRan(true, false, true) && !SimbotWaterCore.EvilBranchRan(true, true, false), "the Sim had Evil: EA's Evil-to-Good branch, left alone");

        // water gate
        Check(SimbotWaterCore.Gate(true, true, false, true, true) == 1, "an autonomous SimBot is refused by life form");
        Check(SimbotWaterCore.Gate(false, true, true, true, true) == 0, "a player's order is never refused");
        Check(SimbotWaterCore.Gate(true, true, false, false, true) == 0, "SimBot gate off: EA's answer");
        Check(SimbotWaterCore.Gate(true, false, true, true, true) == 2, "an autonomous Hydrophobic Sim at a water play site");
        Check(SimbotWaterCore.Gate(true, false, true, true, false) == 0, "Hydrophobic gate off: EA's answer");
        Check(SimbotWaterCore.Gate(true, true, true, false, true) == 2, "a Hydrophobic SimBot with the SimBot gate off: the trait gate");
        Check(SimbotWaterCore.Gate(true, false, false, true, true) == 0, "any other Sim: EA's answer");

        // mermaid
        Check(SimbotWaterCore.MermaidDrops(false, false, true), "a Hydrophobic Sim becomes a mermaid: the trait goes");
        Check(!SimbotWaterCore.MermaidDrops(true, false, true), "a restore (load, travel): untouched");
        Check(!SimbotWaterCore.MermaidDrops(false, true, true), "already a mermaid before EA's method: untouched");
        Check(!SimbotWaterCore.MermaidDrops(false, false, false), "no Hydrophobic: nothing");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
