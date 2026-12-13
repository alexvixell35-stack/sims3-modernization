using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of TraitAuditCore (mods/ts3fixes/src/TraitAudit.cs, docs/2021): the household gate, the trait
// commodity rebuild, the stale Neurotic handle, the opposite-trait filter, the newborn marker rule, the temporary
// trait swap mark, the CAS rebind test and the CAS keep list.
static class TraitAuditTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static List<short> L(params short[] a) { return new List<short>(a); }

    static bool Same(List<short> a, params short[] b)
    {
        if (a.Count != b.Length) return false;
        for (int i = 0; i < b.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // EA's MakeOpposite pick over a conflict list: how many of the list's entries are the trait itself
    static int SelfPicks(ulong[] list, ulong self, bool fix)
    {
        int n = 0;
        if (fix) { foreach (int i in TraitAuditCore.NotSelf(list, self)) if (list[i] == self) n++; }
        else foreach (ulong g in list) if (g == self) n++;
        return n;
    }

    static int Main()
    {
        // household gate
        Check(TraitAuditCore.Applies(true, false, false), "base switch on, NPC: acts");
        Check(!TraitAuditCore.Applies(true, false, true), "base switch on, household Sim: does not act");
        Check(TraitAuditCore.Applies(true, true, true), "base + hh, household Sim: acts");
        Check(!TraitAuditCore.Applies(false, true, true) && !TraitAuditCore.Applies(false, true, false), "hh alone: does nothing");
        Check(!TraitAuditCore.Applies(false, false, false), "both off: nothing");

        // commodity lists as AddElement builds them
        Check(Same(TraitAuditCore.Commodities(new short[][] { new short[] { 3, 0, 5 }, null, new short[] { 3 }, new short[0] }), 3, 5, 3),
            "Undefined (0) skipped, null array skipped, order and duplicates kept");
        Check(TraitAuditCore.Commodities(null).Count == 0, "no traits: empty");

        // which lists are rebuilt
        Check(TraitAuditCore.LostEntries(L(), L(3, 5)), "empty after a load, traits name two: rebuilt");
        Check(TraitAuditCore.LostEntries(null, L(3)), "null list: rebuilt");
        Check(!TraitAuditCore.LostEntries(L(), L()), "empty, traits name none: left");
        Check(!TraitAuditCore.LostEntries(L(5, 3), L(3, 5)), "complete in another order: left (idempotent)");
        Check(TraitAuditCore.LostEntries(L(5), L(3, 5)), "loaded Sim that gained one trait since: rebuilt");
        Check(TraitAuditCore.LostEntries(L(3), L(3, 3)), "one of a duplicate pair missing: rebuilt");
        Check(!TraitAuditCore.LostEntries(L(3, 3, 5, 5), L(3, 5)), "doubled by EA's copy constructor: left");
        Check(!TraitAuditCore.LostEntries(L(7), L(3, 5)), "holds an entry the traits do not explain: left");
        Check(!TraitAuditCore.LostEntries(L(3, 3), L(3, 5, 5)), "more of one entry than expected: left");
        // the pass twice: the rebuilt list is the expected one, so the second pass finds nothing
        List<short> exp = TraitAuditCore.Commodities(new short[][] { new short[] { 4, 4 }, new short[] { 9 } });
        Check(TraitAuditCore.LostEntries(L(), exp) && !TraitAuditCore.LostEntries(new List<short>(exp), exp), "second pass over a rebuilt list: nothing");

        Check(TraitAuditCore.EmptyButExpected(0, 2) && !TraitAuditCore.EmptyButExpected(0, 0) && !TraitAuditCore.EmptyButExpected(1, 2), "status: empty counts only when the traits name commodities");

        // stale Neurotic handle
        Check(TraitAuditCore.StaleHandle(true, false), "handle set, no timer: stale");
        Check(!TraitAuditCore.StaleHandle(true, true), "handle set, timer pending: kept");
        Check(!TraitAuditCore.StaleHandle(false, false), "invalid handle: nothing to clear");

        // opposite-trait filter (Brave 10 / Coward 11 share a set: EA's list for Brave is { Brave, Coward })
        ulong[] brave = { 10, 11 };
        Check(SelfPicks(brave, 10, false) == 1, "EA: the trait is in its own conflict list");
        Check(SelfPicks(brave, 10, true) == 0 && TraitAuditCore.NotSelf(brave, 10).Count == 1 && brave[TraitAuditCore.NotSelf(brave, 10)[0]] == 11, "fix: only the opposite is left");
        Check(TraitAuditCore.NotSelf(new ulong[] { 10 }, 10).Count == 0, "a trait alone in its set: no pick, the trait stays");
        Check(TraitAuditCore.NotSelf(new ulong[] { 11, 12 }, 10).Count == 2, "a list without the trait: unchanged");
        Check(TraitAuditCore.NotSelf(null, 10).Count == 0 && TraitAuditCore.NotSelf(new ulong[0], 10).Count == 0, "null / empty list");

        // newborn markers
        ulong[] markers = { 100, 101, 102 };
        Check(TraitAuditCore.Gained(markers, new List<ulong>(), new List<ulong> { 100, 7 }).Count == 1, "a marker gained in AssignTraits is dropped, a non-marker is not");
        Check(TraitAuditCore.Gained(markers, new List<ulong> { 100 }, new List<ulong> { 100, 102 })[0] == 102, "a marker the Sim had before the call is kept");
        Check(TraitAuditCore.Gained(markers, null, new List<ulong>()).Count == 0, "no marker: nothing");

        // newborn scope: baby has no household in AssignTraits, the parents decide
        Check(!TraitAuditCore.BabyIsPlayer(false, false, true, false, true, false), "two NPC parents: NPC baby");
        Check(TraitAuditCore.BabyIsPlayer(false, false, true, true, true, false), "household mother: household baby");
        Check(TraitAuditCore.BabyIsPlayer(false, false, true, false, true, true), "household father: household baby");
        Check(!TraitAuditCore.BabyIsPlayer(false, false, true, false, false, false), "NPC mother, no father (alien): NPC baby");
        Check(TraitAuditCore.BabyIsPlayer(false, false, false, false, false, false), "no parent, no household: unknown = household");
        Check(TraitAuditCore.BabyIsPlayer(true, true, true, false, true, false), "baby already in the active household: household");
        Check(!TraitAuditCore.BabyIsPlayer(true, false, false, false, false, false), "baby in an NPC household, no parent: NPC");

        // temporary trait swap: the mark and the lost-trait rule
        Check(TraitAuditCore.SwapMarked(new ulong[] { 0, 11 }), "the fix's swap (mark first): ended the fix's way");
        Check(TraitAuditCore.SwapMarked(new ulong[] { 0 }), "the fix's swap that removed nothing (no visible trait): still marked");
        Check(!TraitAuditCore.SwapMarked(new ulong[] { 11 }), "EA's swap: EA's OnRemoval");
        Check(!TraitAuditCore.SwapMarked(new ulong[] { 11, 0 }), "guid 0 not first: not the mark");
        Check(!TraitAuditCore.SwapMarked(null) && !TraitAuditCore.SwapMarked(new ulong[0]), "no list / a list already cleared: EA's OnRemoval");
        Check(TraitAuditCore.SwapLost(false, false), "re-add failed, trait absent: lost, counted");
        Check(!TraitAuditCore.SwapLost(true, true), "re-add worked: not lost");
        Check(!TraitAuditCore.SwapLost(false, true), "re-add failed because the Sim has the trait again: not lost");

        // CAS accept: the manager copy points at the CAS copy
        Check(TraitAuditCore.BoundElsewhere(false), "manager bound to another description: rebound");
        Check(!TraitAuditCore.BoundElsewhere(true), "manager bound to its own description: left");

        // CAS trait edit of an existing Sim: Witch 700 and Vampire 701 hidden, reward 800, visible 10 / 11
        Check(TraitAuditCore.CasKeep(false) && !TraitAuditCore.CasKeep(true), "hidden and reward traits are listed, visible ones are the UI's");
        List<ulong> lost = TraitAuditCore.CasRestore(new List<ulong> { 700, 701, 800 }, new List<ulong> { 701 });
        Check(lost.Count == 2 && lost[0] == 700 && lost[1] == 800, "EA kept Vampire: Witch and the reward come back, in order");
        Check(TraitAuditCore.CasRestore(new List<ulong> { 700 }, new List<ulong> { 700 }).Count == 0, "nothing lost: nothing added");
        Check(TraitAuditCore.CasRestore(new List<ulong> { 700, 800 }, new List<ulong>()).Count == 2 && TraitAuditCore.CasRestore(new List<ulong> { 700 }, null).Count == 1, "EA kept nothing / no list after: all come back");
        Check(TraitAuditCore.CasRestore(new List<ulong>(), new List<ulong> { 701 }).Count == 0 && TraitAuditCore.CasRestore(null, null).Count == 0, "a Sim with no hidden or reward trait / no list (new Sim, switch off): EA's result");
        Check(TraitAuditCore.CasRestore(new List<ulong> { 700, 700 }, new List<ulong>()).Count == 1, "a guid listed twice is added once");
        Check(TraitAuditCore.CasAddHidden(false) && !TraitAuditCore.CasAddHidden(true), "hidden trait: AddElement hidden; reward trait: not hidden");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
