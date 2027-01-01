using System;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // What venueintensity and nearvenue share for the scoring on the second thread (AutShadow, Mode 3; docs/12739). That thread
    // writes nothing but its own Result; the game's thread adds the numbers to the counters when the run is finished.
    // Counters, two blocks of four: [124380-124383] venueintensity, [124384-124387] nearvenue: scores that keep the wrong column /
    // the score without the distance because the switch is off; answered right; errors; handed back to the game's thread.
    // venueintensity's count both threads (on the game's thread as they happen), nearvenue's only the second one (the game's
    // thread has 1431-1440). [124388] copies of a venue type's tuning made.
    public static partial class Fixes
    {
        const int kCSt = 124380, kStN = 8, kCStCopies = 124388;
        const int kStViWould = 0, kStViDone = 1, kStViErr = 2, kStViBack = 3, kStNvWould = 4, kStNvDone = 5, kStNvErr = 6, kStNvBack = 7;

        static bool sStPose;  // the forced checks only: this call takes the second thread's way, on the game's thread

        static bool StSecond() { return sStPose || OnWorker(); }

        static void StCount(int slot, bool second)
        {
            if (!second) { PatchCounters()[kCSt + slot]++; return; }
            Result r = sCurRes;
            if (r != null) r.St[slot]++;
        }

        // second thread: this meta object's pairs are left to the game's thread
        static void StHandBack(int slot)
        {
            StCount(slot, true);
            if (!sStPose) AutShadowNative.Abort(kReasonModType);
        }

        // game's thread, the run is finished: its numbers into the counters
        static void StFlush(Result r, int[] c)
        {
            for (int i = 0; i < kStN; i++) { c[kCSt + i] += r.St[i]; }
            c[1439] += r.St[kStNvBack];
            if (r.St[kStViBack] > 0) sViAgain = true;  // a copy was missing: ViReady looks at all of them again
            Array.Clear(r.St, 0, kStN);
        }

        static string StResult(string sw, int slot)
        {
            int[] c = PatchCounters();
            return sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1]
                + ", errors " + (slot + 2) + "=" + c[slot + 2] + ", handed back " + (slot + 3) + "=" + c[slot + 3];
        }
    }
}
