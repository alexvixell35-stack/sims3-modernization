using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // bathpjpick (tuning kBathPjPick, ON by default, logic and performance improvement; docs/4201).
    //
    // [verified, decompiled Sim.GetOutfitForClothingChange] Getting out of a bath or shower (reason GettingOutOfBath; showers,
    // tubs, sinks, saunas, sonic showers, deodorant and others, and again in SwitchOutfitHelper.ReInit after an abort) EA asks
    // "will the Sim sleep next?" to pick pyjamas. With an empty queue it answers that with Autonomy.FindBestAction(): a full local
    // autonomy search (scores every reachable interaction, builds an InteractionInstance and throws it away) whose only use is
    // whether that action's posture needs Sleeping on this lot. The very next EA line already tests bedtime
    // (HoursUntilWakeupTime) for the same pick.
    // Fix: for that one query the search is skipped (Autonomy.FindBestAction answers null while this Sim's GettingOutOfBath query
    // runs), and EA's own test for "may this Sim go to sleep by himself" stands in for it: BedSleep.CanSleep(sim, autonomous), the
    // gate every autonomous bed pick has to pass. It is true with the Sleepy, Tired or Exhausted moodlet range (shipped: Energy -60 or
    // lower) at any hour, or in the 8 hours before waking with Energy at or below
    // kEnergyThresholdBelowWhichTheyWantToSleepWhenSleepyDuringTheirBedTime (shipped 50; the -60 in the code is only its default),
    // and false for a Sim who is Buzzed, holds a crying baby, or may not sleep on this lot. A bed on the lot is needed too, as the
    // search would find none without one. A queued next interaction (a player order included) is still read first, exactly as EA does.
    // Differences from EA: a sleepy Sim whose best action would have been something else (food, toilet) now dresses in pyjamas, and
    // one who is not sleepy but whose best action would have been a sleep dresses in its EA fallback (everyday, career before work,
    // party clothes). The outfit only; what the Sim does next is chosen by EA's autonomy as before.
    //
    // Counters: [38810] search skipped (NPC), [38811] search skipped (household or selected Sim), [38812] errors, [38813] would
    // (the search ran with the runtime switch off), [38814] pyjamas picked by the predictor.
    // Check: BathPjPickChecks.cs.
    public static partial class Fixes
    {
        const int kBppNpc = 38810, kBppHh = 38811, kBppErrors = 38812, kBppWould = 38813, kBppSleep = 38814;
        static Sim sBppSim;       // the Sim whose GettingOutOfBath query runs now (the query does not yield while it is set)
        static bool sBppSkipped;  // FindBestAction was skipped for it
        static bool sBppReady;

        static void ApplyBathPjPick()
        {
            if (!ShortcutOn("bathpjpick")) return;
            sBppReady = Patch(typeof(Autonomy), "FindBestAction", Type.EmptyTypes, typeof(BppAutHook), "FbaHook", "FbaOrig")
                && Patch(typeof(Sim), "GetOutfitForClothingChange", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories).MakeByRefType() },
                    typeof(BppSimHook), "GofHook", "GofOrig");
        }

        // Pure (also used by the check): would the Sim sleep next, by EA's own sleep test?
        internal static bool BppWouldSleep(bool canSleep, bool mummy, uint beds) { return canSleep && !mummy && beds > 0; }

        static bool BppPredict(Sim s)
        {
            return s.LotCurrent != null && s.Motives != null && s.Autonomy != null
                && BppWouldSleep(BedSleep.CanSleep(s, true), s.SimDescription.IsMummy, s.LotCurrent.CountObjects<IBed>());
        }

        public class BppSimHook
        {
            public bool GofHook(Sim.ClothesChangeReason reason, out OutfitCategories category)
            {
                if (reason != Sim.ClothesChangeReason.GettingOutOfBath || !sBppReady || sBppSim != null) return GofOrig(reason, out category);
                Sim s = (Sim)(object)this;
                bool res;
                sBppSim = s; sBppSkipped = false;
                try { res = GofOrig(reason, out category); }
                finally { sBppSim = null; }
                if (!sBppSkipped) return res;
                // EA's branch reached FindBestAction and got null: EA's own sleep pick comes first in that branch, so the
                // predictor's pyjamas win over its later fallbacks, as a sleep action found by the search would have.
                try
                {
                    if (category != OutfitCategories.Sleepwear && BppPredict(s))
                    {
                        PatchCounters()[kBppSleep]++;
                        category = OutfitCategories.Sleepwear;
                        res = category != s.CurrentOutfitCategory;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBppErrors]++; }
                return res;
            }
            public bool GofOrig(Sim.ClothesChangeReason reason, out OutfitCategories category) { category = OutfitCategories.None; return false; } // receives Sim.GetOutfitForClothingChange's original header
        }

        public class BppAutHook
        {
            public InteractionInstance FbaHook()
            {
                Sim s = sBppSim;
                if (s == null || ((Autonomy)(object)this).Actor != s) return FbaOrig();
                int[] c = PatchCounters();
                if (!ShortcutOn("bathpjpick")) { c[kBppWould]++; return FbaOrig(); }  // switch flipped off after load: EA's search
                sBppSkipped = true;
                c[IsPlayerSim(s) ? kBppHh : kBppNpc]++;
                return null;
            }
            public InteractionInstance FbaOrig() { return null; } // receives Autonomy.FindBestAction()'s original header
        }
    }
}
