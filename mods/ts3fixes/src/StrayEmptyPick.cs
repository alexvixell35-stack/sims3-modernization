using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // strayemptypick (tuning kStrayEmptyPick, ON by default, restores EA intent; docs/5600).
    //
    // [verified, decompiled StrayPets.GetStrayForLot] On a lot with a household (the active home every few hours, or any
    // residential lot of the random visit), each free stray goes to one of three lists by its liking with the household:
    // high (>= kActiveHouseholdVisitLTRThreshold with any member), low (<= kActiveHouseholdVisitLowLTRThreshold) or rest.
    // A failed high roll adds high to rest, adds low only on the kActiveHouseholdVisitChanceIncludeLowLTR roll, then picks
    // RandomUtil.GetRandomObjectFromList(rest). When every free stray is low (a household that mistreated all of them), that
    // list is empty on the failed low roll and EA's pick throws ArgumentException("The list is empty.").
    // [verified, AlarmManager] the pick runs in StrayPets.StrayPetHelper, the repeating "Stray Pet Alarm"; a repeating
    // alarm whose callback throws is removed. So no stray visits any lot for the rest of the session.
    // Fix: the empty pick means no visit this hour (EA's own answer when it finds no free stray: null). It rides
    // straycap's swap of GetStrayForLot (ScGateHook.StrayHook calls SepPick instead of StrayOrig), no second swap; the
    // switch is read on each call. All households: an EA bug fix that only stops the throw.
    //
    // Counters: [47200] fixed (empty pick, no visit this hour), [47201] would (switch off, EA threw), [47202] errors.
    public static partial class Fixes
    {
        const int kSepFixed = 47200, kSepWould = 47201, kSepErrors = 47202;
        const string kSepEmpty = "The list is empty.";  // RandomUtil.GetRandomObjectFromList's message

        // Pure (also used by the check): is this EA's empty-list pick, the only throw GetStrayForLot's own code makes?
        internal static bool SepEmptyPick(Exception e)
        {
            ArgumentException a = e as ArgumentException;
            return a != null && a.Message == kSepEmpty;
        }

        // StrayHook's call of EA's GetStrayForLot: an empty pick returns null (no visit) with the switch on.
        static SimDescription SepPick(Lot lot, out float visitLength)
        {
            visitLength = 0f;
            try
            {
                return ScGateHook.StrayOrig(lot, out visitLength);
            }
            catch (ResetException) { throw; }
            catch (ArgumentException e)
            {
                if (!SepSwallow(e)) throw;
                visitLength = 0f;
                return null;
            }
        }

        // Counts the throw; true = it is EA's empty pick and the switch is on. A method of its own on purpose: a try block
        // inside SepPick's catch would make its `throw;` raise ExecutionEngineException. [verified, docs/data/mint-opcode-spec.csv
        // leave] the game's Mono clears the pending exception on any `leave` inside the running catch handler, also the end
        // of a nested try; rethrow then has nothing to raise.
        static bool SepSwallow(ArgumentException e)
        {
            try
            {
                if (!SepEmptyPick(e)) return false;
                bool on = ShortcutOn("strayemptypick");
                PatchCounters()[on ? kSepFixed : kSepWould]++;
                return on;
            }
            catch (Exception) { PatchCounters()[kSepErrors]++; return false; }
        }

        // StrayEmptyPickCheck run|result (read-only). Rows: EA's empty-list throw is caught, any other exception is not.
        // live: free strays and how many dislike the active household (all low = the case). result: one line, also logged.
        public static object StrayEmptyPickCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "strayemptypick result (switch " + (ShortcutOn("strayemptypick") ? "on" : "off") + "): would " + kSepWould + "=" + c[kSepWould]
                    + ", fixed " + kSepFixed + "=" + c[kSepFixed] + ", errors " + kSepErrors + "=" + c[kSepErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "strayemptypick <run|result>";
            bool on = ShortcutOn("strayemptypick");
            bool rows = SepEmptyPick(new ArgumentException(kSepEmpty)) && !SepEmptyPick(new ArgumentException("x"))
                && !SepEmptyPick(new InvalidOperationException(kSepEmpty)) && !SepEmptyPick(null);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "strayemptypick check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; hooks=" + EpSwapCount(typeof(ScGateHook))
                + "/4 (straycap's swap); verdict: " + verdict + "; would " + kSepWould + "=" + c[kSepWould] + ", fixed " + kSepFixed + "=" + c[kSepFixed]
                + ", errors " + kSepErrors + "=" + c[kSepErrors];
        }
    }
}
