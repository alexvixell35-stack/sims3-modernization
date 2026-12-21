using System;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bartendercount (tuning kBartenderCount, ON by default: restores EA's intended behavior; docs/2581). EA bug fix
    // [verified, decompiled BartenderService / BartenderServiceSituation]: the extra bartenders of a multi-bar hire are counted
    // in three global statics (sFirstBartender, sNumAdditionalBartendersRequested, sNumAdditionalBartenders, persisted).
    // Bartending.Init of the first bartender on a lot with more than one bar sets sFirstBartender, zeroes both counts and
    // stores the number the player asks for. WaitToRoute.Init counts an extra only while sFirstBartender is set (and is not
    // that Sim). The first bartender's Dispose zeroes sFirstBartender only; the two counts stay. NeedsAssignment, for a lot
    // that is not requested but has a bartender assigned, answers sNumAdditionalBartenders < sNumAdditionalBartendersRequested.
    // So when the first bartender goes (dismissed, reset, shift over) before every extra was assigned, the counts are stale:
    // every Service.Simulate pass (a few sim-minutes) assigns one more bartender to that lot, and to any later hire's lot,
    // and none of them is counted (sFirstBartender is 0), so it never stops while one of them is still assigned.
    // Fix: when EA's NeedsAssignment says yes only through that second branch (the lot is not requested) and no first
    // bartender is on the job, the answer is no, and the two counts are zeroed (the values EA sets at the next multi-bar
    // hire). A real request (the phone) and a live multi-bar hire stay EA's. Every lot and household: NPC service spawning,
    // nothing teleported, faked or saved differently beyond EA's own zero values. The hook goes in only when on at load.
    // Counters [13610] extra bartenders refused on stale counts, [13611] stale counts zeroed, [13612] errors,
    // [14500] would: switch off, EA's yes rests only on the stale counts (EA's answer returned).
    public static partial class Fixes
    {
        const int kBtcRefused = 13610, kBtcZeroed = 13611, kBtcErrors = 13612, kBtcWould = 14500;

        static void ApplyBartenderCount()
        {
            if (!ShortcutOn("bartendercount")) return;
            Patch(typeof(BartenderService), "NeedsAssignment", typeof(BtcHook), "NeedsHook", "NeedsOrig");
        }

        // Agent check: hooks, switch, EA's three statics now, counters.
        public static string BartenderCountCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "bartendercount result (switch " + (ShortcutOn("bartendercount") ? "on" : "off") + "): would 14500=" + c[kBtcWould]
                    + ", fixed 13610=" + c[kBtcRefused] + ", errors 13612=" + c[kBtcErrors] + ", zeroed 13611=" + c[kBtcZeroed];
                DiagLine(line);
                return line;
            }
            return "bartendercount " + what + ": hooks=" + EpSwapCount(typeof(BtcHook)) + "/1 switch=" + (ShortcutOn("bartendercount") ? 1 : 0)
                + " first=" + (BartenderService.sFirstBartender != 0 ? 1 : 0) + " asked=" + BartenderService.sNumAdditionalBartendersRequested
                + " extra=" + BartenderService.sNumAdditionalBartenders
                + " stale=" + (BartenderService.sFirstBartender == 0 && BartenderService.sNumAdditionalBartenders < BartenderService.sNumAdditionalBartendersRequested ? 1 : 0)
                + " refused=" + c[kBtcRefused] + " zeroed=" + c[kBtcZeroed] + " errors=" + c[kBtcErrors];
        }

        // Swapped onto BartenderService.NeedsAssignment: `this` is EA's service.
        public class BtcHook
        {
            public bool NeedsHook(Lot lot)
            {
                bool ea = NeedsOrig(lot);
                if (!ea) return ea;  // same pre-filter on and off; the read-only detection below runs with the switch off too
                try
                {
                    Service svc = (Service)(object)this;
                    if (!BartenderCountCore.Refuse(ea, svc.IsServiceRequested(lot), BartenderService.sFirstBartender != 0)) return ea;
                    int[] c = PatchCounters();
                    if (!ShortcutOn("bartendercount")) { c[kBtcWould]++; return ea; }
                    c[kBtcRefused]++;
                    if (BartenderService.sNumAdditionalBartendersRequested != 0 || BartenderService.sNumAdditionalBartenders != 0)
                    {
                        BartenderService.sNumAdditionalBartendersRequested = 0;
                        BartenderService.sNumAdditionalBartenders = 0;
                        c[kBtcZeroed]++;
                    }
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtcErrors]++; }
                return ea;
            }
            public bool NeedsOrig(Lot lot) { return false; } // receives BartenderService.NeedsAssignment
        }
    }
}
