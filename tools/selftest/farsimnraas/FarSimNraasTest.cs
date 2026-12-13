using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Ts3Fixes;
using C = Ts3Fixes.FarSimNraasCore;

// Offline self-check of FS-14 (mods/ts3fixes/src/FarSimNraasCore.cs, docs/355 §8.6): StoryProgression found by name only in a
// fake assembly (full, one type renamed, wrong assembly name), the docs/345 §14 compat stand-down, and the wake-first rule of
// a story action on a parked Sim. Mutation case: a wake that leaves the Sim parked must count ownerConflict.
// args: <fake full dll> <fake partial dll> <other dll>
static class FarSimNraasTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    // Fake park table: Sim ids that sleep; Wake drops the id unless the mutation keeps it (a restore that did nothing).
    sealed class Park : C.IPark
    {
        public readonly HashSet<int> Sleeping = new HashSet<int>();
        public bool BrokenWake;
        public int Wakes;
        public bool Asleep(object sim) { return sim is int && Sleeping.Contains((int)sim); }
        public void Wake(object sim, int kind) { Wakes++; if (!BrokenWake) Sleeping.Remove((int)sim); }
    }

    static int Main(string[] a)
    {
        Check(C.Detect(AppDomain.CurrentDomain.GetAssemblies()) == -1, "nothing loaded: not detected");
        Assembly full = Assembly.Load(File.ReadAllBytes(a[0])), other = Assembly.Load(File.ReadAllBytes(a[2]));
        Check(C.Detect(AppDomain.CurrentDomain.GetAssemblies()) == 3, "the AppDomain scan (the game path) finds the loaded fake");
        Assembly part = Assembly.Load(File.ReadAllBytes(a[1]));
        Check(C.Detect(new Assembly[] { other, full }) == 3, "fake StoryProgression: 3 manager types found");
        Check(C.Detect(new Assembly[] { part }) == 2, "renamed type: loaded, 2 of 3 found");
        Check(C.Detect(new Assembly[] { other }) == -1, "mutation: another assembly name with the same types is not StoryProgression");

        Check(C.CompatStandDown(3, false) && C.CompatStandDown(0, false), "SP loaded, switch off: stand down (types found or not)");
        Check(!C.CompatStandDown(3, true) && !C.CompatStandDown(-1, false), "switch on, or SP not loaded: no stand-down");

        Park p = new Park();
        p.Sleeping.Add(7);
        int conflicts = 0;
        Check(C.Touch(p, 8, C.KAdd, true) == C.ANone && p.Wakes == 0, "live Sim: no wake");
        Check(C.Touch(p, null, C.KAdd, true) == C.ANone, "no body: nothing to do");
        Check(C.Touch(p, 7, C.KRemove, false) == C.AOff && p.Wakes == 0 && p.Sleeping.Contains(7), "switch off: counted, no wake, still parked");
        int r = C.Touch(p, 7, C.KRemove, true);
        if (r == C.AConflict) conflicts++;
        Check(r == C.AWake && !p.Sleeping.Contains(7) && p.Wakes == 1, "switch on: the Sim wakes before the action");
        Check(C.Touch(p, 7, C.KAdd, true) == C.ANone && p.Wakes == 1, "second action of the same move: already live");
        Check(conflicts == 0, "ownerConflict 0 with the wake");

        Park m = new Park();
        m.BrokenWake = true;
        foreach (int k in new int[] { C.KAdd, C.KRemove, C.KJoin, C.KLeave, C.KAge })
        {
            m.Sleeping.Add(100 + k);
            if (C.Touch(m, 100 + k, k, true) == C.AConflict) conflicts++;
        }
        Check(conflicts == 5, "mutation: a wake that leaves the Sim parked counts ownerConflict for every kind (" + conflicts + ")");
        Check(C.kKindName.Length == 5, "a name per kind");

        Console.WriteLine(fails == 0 ? "farsimnraas selftest: PASS" : "farsimnraas selftest: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
