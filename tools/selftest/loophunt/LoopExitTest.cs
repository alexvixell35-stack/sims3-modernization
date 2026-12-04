using System;
using Ts3Fixes;

// Offline self-check of LoopExitCore (docs/958 §7): for every input of each wait rule,
//  - where EA's loop leaves, the fix leaves the same way (kDone): the normal path is EA's;
//  - the fix only sleeps where EA sleeps too (it never waits longer than EA);
//  - a stuck state EA sleeps in forever ends within the cap, at once on a cancel, and a missing partner ends where EA throws.
static class LoopExitTest
{
    static int sFails, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; if (sFails < 30) Console.WriteLine("FAIL " + what); } }

    static readonly bool[] kB = { false, true };
    const long kCapN = 50;
    static readonly long[] kN = { 0, 1, kCapN - 1, kCapN, kCapN + 7 };

    // run a wait until it leaves or `limit` turns; returns the turns taken (limit = never left) and the last verdict
    delegate int Turn(long n);
    static long Drive(Turn t, long limit, out int last)
    {
        last = LoopExitCore.kWait;
        for (long n = 0; n < limit; n++) { last = t(n); if (last != LoopExitCore.kWait) return n; }
        return limit;
    }

    static void Main()
    {
        const int W = LoopExitCore.kWait, D = LoopExitCore.kDone;
        int last;

        // hhcreatecap
        foreach (bool f in kB) foreach (bool g in kB) foreach (long n in kN)
        {
            int fix = LoopExitCore.HhWait(f, g, n, kCapN), ea = LoopExitCore.EaHhWait(f, g);
            string s = "hh field=" + f + " flag=" + g + " n=" + n;
            if (ea == D) Check(fix == D, s + ": EA leaves, the fix leaves the same way");
            if (fix == W) Check(ea == W, s + ": the fix only waits where EA waits");
            if (!f && !g) Check(fix == LoopExitCore.kTakeOver, s + ": flag cleared without a household, the waiter creates it");
            if (!f && g && n < kCapN) Check(fix == W, s + ": a creator still at work is waited for");
        }
        Check(Drive(delegate(long n) { return LoopExitCore.EaHhWait(false, true); }, 100000, out last) == 100000, "hh stuck flag: EA never leaves");
        Check(Drive(delegate(long n) { return LoopExitCore.HhWait(false, true, n, kCapN); }, 100000, out last) == kCapN && last == LoopExitCore.kTakeOver, "hh stuck flag: the fix takes over at the cap");
        Check(Drive(delegate(long n) { return LoopExitCore.HhWait(n >= 3, true, n, kCapN); }, 100000, out last) == 3 && last == D, "hh creator finishes after 3 turns: done after 3, as EA");

        // cleanpetwait
        foreach (bool q in kB) foreach (bool c in kB) foreach (long n in kN)
        {
            int fix = LoopExitCore.PetWait(q, c, n, kCapN), ea = LoopExitCore.EaPetWait(q, c);
            string s = "pet queued=" + q + " cancel=" + c + " n=" + n;
            if (ea == D) Check(fix == D, s + ": EA leaves, the fix leaves the same way");
            if (fix == W) Check(ea == W, s + ": the fix only waits where EA waits");
            if (q && c) Check(fix == LoopExitCore.kCancel, s + ": a cancelled cleaner stops waiting");
            if (q && !c && n < kCapN) Check(fix == W, s + ": a jump-off still queued is waited for");
        }
        Check(Drive(delegate(long n) { return LoopExitCore.EaPetWait(true, n >= 5); }, 100000, out last) == 100000, "pet jump-off stuck, cleaner cancelled: EA never leaves");
        Check(Drive(delegate(long n) { return LoopExitCore.PetWait(true, n >= 5, n, kCapN); }, 100000, out last) == 5 && last == LoopExitCore.kCancel, "pet jump-off stuck, cancel at 5: the fix stops at 5");
        Check(Drive(delegate(long n) { return LoopExitCore.PetWait(true, false, n, kCapN); }, 100000, out last) == kCapN && last == LoopExitCore.kCap, "pet jump-off stuck: the fix stops at the cap");
        Check(Drive(delegate(long n) { return LoopExitCore.PetWait(n < 4, false, n, kCapN); }, 100000, out last) == 4 && last == D, "pet jumps off after 4 turns: done after 4, as EA");

        // babywaitcap
        foreach (bool gone in kB) foreach (bool rh in kB) foreach (bool c in kB) foreach (long n in kN)
        {
            int fix = LoopExitCore.PartnerWait(gone, rh, c, n, kCapN), ea = LoopExitCore.EaPartnerWait(gone, rh, c);
            string s = "baby gone=" + gone + " inRH=" + rh + " cancel=" + c + " n=" + n;
            if (ea == D) Check(fix == D, s + ": EA leaves, the fix leaves the same way");
            if (fix == W) Check(ea == W, s + ": the fix only waits where EA waits");
            if (ea == LoopExitCore.kThrow) Check(fix == LoopExitCore.kGone, s + ": EA throws on a missing partner, the fix ends the wait");
            if (!gone && rh && c) Check(fix == LoopExitCore.kCancel, s + ": a cancelled Sim stops waiting");
            if (!gone && rh && !c && n < kCapN) Check(fix == W, s + ": a partner still inside is waited for");
        }
        Check(Drive(delegate(long n) { return LoopExitCore.EaPartnerWait(false, true, false); }, 100000, out last) == 100000, "partner held in the rabbit hole: EA never leaves");
        Check(Drive(delegate(long n) { return LoopExitCore.PartnerWait(false, true, false, n, kCapN); }, 100000, out last) == kCapN && last == LoopExitCore.kCap, "partner held: the fix stops at the cap");
        Check(Drive(delegate(long n) { return LoopExitCore.PartnerWait(false, n < 9, false, n, kCapN); }, 100000, out last) == 9 && last == D, "partner leaves after 9 turns: done after 9, as EA");

        // siblingwaitcap
        foreach (bool h in kB) foreach (bool gone in kB) foreach (bool self in kB) foreach (bool c in kB) foreach (long n in kN)
        {
            int fix = LoopExitCore.SimWait(h, gone, self, c, n, kCapN), ea = LoopExitCore.EaSimWait(h, gone, self, c);
            string s = "sib held=" + h + " gone=" + gone + " self=" + self + " cancel=" + c + " n=" + n;
            if (ea == D) Check(fix == D, s + ": EA leaves, the fix leaves the same way");
            if (fix == W) Check(ea == W, s + ": the fix only waits where EA waits");
            if (ea == LoopExitCore.kThrow) Check(fix == LoopExitCore.kGone, s + ": EA throws on a missing Sim, the fix ends the wait");
            if (!gone && h && self) Check(fix == LoopExitCore.kSelf, s + ": a wait on its own task (deadlock) ends at once");
            if (!gone && h && !self && c) Check(fix == LoopExitCore.kCancel, s + ": a cancelled Sim stops waiting");
            if (!gone && h && !self && !c && n < kCapN) Check(fix == W, s + ": a held Sim is waited for");
        }
        Check(Drive(delegate(long n) { return LoopExitCore.EaSimWait(true, false, false, false); }, 100000, out last) == 100000, "sibling wait held: EA never leaves");
        Check(Drive(delegate(long n) { return LoopExitCore.SimWait(true, false, false, false, n, kCapN); }, 100000, out last) == kCapN && last == LoopExitCore.kCap, "sibling wait held: the fix stops at the cap");
        Check(Drive(delegate(long n) { return LoopExitCore.SimWait(n < 6, false, false, false, n, kCapN); }, 100000, out last) == 6 && last == D, "sibling wait released after 6 turns: done after 6, as EA");
        Check(Drive(delegate(long n) { return LoopExitCore.SimWait(true, false, true, false, n, kCapN); }, 100000, out last) == 0 && last == LoopExitCore.kSelf, "sibling wait on its own task: ends at once");
        // playpen spin: no yield for the first kSpinPasses passes (EA's terminating cases), yields after
        Check(!LoopExitCore.SpinYield(0) && !LoopExitCore.SpinYield(LoopExitCore.kSpinPasses - 1) && LoopExitCore.SpinYield(LoopExitCore.kSpinPasses), "playpen spin: EA's first passes unchanged, then a yield");

        Console.WriteLine(sFails == 0 ? "loophunt selftest: ok (" + sChecks + " checks)" : "loophunt selftest: " + sFails + " FAIL of " + sChecks);
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
