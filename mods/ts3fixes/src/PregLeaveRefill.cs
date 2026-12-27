using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // pregleaverefill (tuning kPregLeaveRefill, ON by default, restores EA intent; docs/2621).
    //
    // [verified, decompiled Pregnancy] EA grants pregnancy leave once, when the bump shows: ShowPregnancy's interaction calls
    // Pregnancy.TryToGiveLeave(), which tops the occupation's paid days off up to kPregnantDaysOff (shipped 4):
    // TakePaidTimeOff(Max(0, 4 - PaidDaysOff)), and TakePaidTimeOff also sets mUnpaidDaysOff = 0 and shows a TNS.
    // Pregnancy.Continue (run from Sim.OnCreation on every fresh Sim object of the mother: an NPC re-spawn, the return from a
    // trip, a household switch or move, and from the world-builder import) calls TryToGiveLeave again whenever
    // IsVisuallyPregnant. So every re-instantiation refills the leave to 4 days (and wipes unpaid days off).
    // Fix: inside Continue only, EA's TryToGiveLeave is skipped when the mother still has paid days off (the leave given at
    // ShowPregnancy is still running). With 0 days left (no job at ShowPregnancy, a new job since), EA's grant runs as before.
    // The ShowPregnancy grant is never touched. No save data, no player order involved.
    //
    // Counters: [13810] refill skipped, [13811] EA's grant let through inside Continue (0 days left), [13812] errors,
    // [14450] would: switch off, leave still running inside Continue, EA refilled it (the bug case).
    public static partial class Fixes
    {
        const int kPlrSkipped = 13810, kPlrLetThrough = 13811, kPlrErrors = 13812, kPlrWould = 14450;
        static int sPlrInContinue;  // depth of Pregnancy.Continue calls on the stack (Continue does not yield)

        static void ApplyPregLeaveRefill()
        {
            if (!ShortcutOn("pregleaverefill")) return;
            Patch(typeof(Pregnancy), "Continue", new Type[] { typeof(Sim), typeof(bool) }, typeof(PlrHook), "ContinueHook", "ContinueOrig");
            Patch(typeof(Pregnancy), "TryToGiveLeave", Type.EmptyTypes, typeof(PlrHook), "LeaveHook", "LeaveOrig");
        }

        // Pure (also used by the check): skip EA's leave grant? Only inside Continue, and only while leave is still running.
        internal static bool PlrSkip(bool inContinue, int paidDaysOff)
        {
            return inContinue && paidDaysOff > 0;
        }

        // EA's grant arithmetic (TryToGiveLeave): the days added.
        internal static int PlrGrant(int daysOff, int paidDaysOff)
        {
            return Math.Max(0, daysOff - paidDaysOff);
        }

        public class PlrHook
        {
            public bool ContinueHook(Sim mom, bool momJustCreated)
            {
                sPlrInContinue++;
                try { return ContinueOrig(mom, momJustCreated); }
                finally { sPlrInContinue--; }
            }
            public bool ContinueOrig(Sim mom, bool momJustCreated) { return false; } // receives Pregnancy.Continue's original body

            public void LeaveHook()
            {
                if (sPlrInContinue > 0)
                {
                    int[] c = PatchCounters();
                    try
                    {
                        Sim mom = ((Pregnancy)(object)this).Mom;
                        Occupation occ = mom == null || mom.CareerManager == null ? null : mom.CareerManager.Occupation;
                        if (occ != null)
                        {
                            // Read-only detection first, so the forced repro's off arm (hook installed at load, switch flipped
                            // off at runtime) counts the refill EA is about to do.
                            if (PlrSkip(true, occ.PaidDaysOff))
                            {
                                if (!ShortcutOn("pregleaverefill")) c[kPlrWould]++;
                                else { c[kPlrSkipped]++; return; }
                            }
                            else if (ShortcutOn("pregleaverefill")) c[kPlrLetThrough]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kPlrErrors]++; }
                }
                LeaveOrig();
            }
            public void LeaveOrig() { } // receives Pregnancy.TryToGiveLeave's original body
        }

        // PregLeaveRefillCheck run|result (read-only). Rows: inside Continue with leave left -> skipped; with 0 days -> EA's
        // grant; outside Continue (ShowPregnancy) -> EA's grant always; EA's arithmetic refills 1 day to 4 (the mutant).
        // live: visibly pregnant Sims with a job, and how many of them have paid days off running.
        public static object PregLeaveRefillCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "pregleaverefill: skipped 13810=" + c[13810] + ", let through 13811=" + c[13811] + ", errors 13812=" + c[13812] + ", would 14450=" + c[kPlrWould];
            if (what == "result")
            {
                string line = "pregleaverefill result (switch " + (ShortcutOn("pregleaverefill") ? "on" : "off") + "): would 14450=" + c[kPlrWould]
                    + ", fixed 13810=" + c[kPlrSkipped] + ", errors 13812=" + c[kPlrErrors] + ", let through 13811=" + c[kPlrLetThrough];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "pregleaverefill <run|result>";
            bool on = ShortcutOn("pregleaverefill");
            int d = Pregnancy.PregnantDaysOff;
            bool rows = PlrSkip(true, 1) && !PlrSkip(true, 0) && !PlrSkip(false, 1) && !PlrSkip(false, 0)
                && PlrGrant(d, 1) == d - 1 && PlrGrant(d, d + 2) == 0;
            int preg = 0, leave = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsVisuallyPregnant) continue;
                Occupation o = s.CareerManager == null ? null : s.CareerManager.Occupation;
                if (o == null) continue;
                preg++;
                if (o.PaidDaysOff > 0) leave++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "pregleaverefill check (switch " + (on ? "on" : "off") + ", kPregnantDaysOff " + d + "): rows=" + rows + "; live: " + preg
                + " visibly pregnant Sims with a job, " + leave + " with paid days off running; hooks=" + EpSwapCount(typeof(PlrHook)) + "/2; verdict: " + verdict + "; " + counters;
        }
    }
}
