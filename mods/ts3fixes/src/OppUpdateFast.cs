using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oppupdatefast (tuning kOppUpdateFast, ON by default: exact; docs/3506).
    //
    // [verified, decompiled Autonomy simulation update (Autonomy.cs ~1014), OpportunityManager.UpdateOpportunities] every Sim's
    // simulation update calls UpdateOpportunities (the active Sim every update, the others about once a sim-minute). It always
    // allocates 7 lists, drains mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget, walks the opportunity table, then calls
    // OpportunityHistory.UpdateRejectedOpportunities and fires OpportunitiesChanged only when something was removed. With no
    // opportunity and nothing queued from travel (most Sims, most of the time) the only effect is UpdateRejectedOpportunities.
    // Fix: a swap of UpdateOpportunities (installed only when on at load): in that case it calls just EA's
    // UpdateRejectedOpportunities; otherwise EA's body runs. Same results, no per-update garbage.
    //
    // Counters: [34648] would (the fast case, runtime switch off), [34649] fast path taken, [34650] errors. 34651-34655 spare.
    // Check: OppUpdateFastChecks.cs.
    public static partial class Fixes
    {
        const int kOufWould = 34648, kOufFast = 34649, kOufErrors = 34650;
        static FieldInfo sOufRemoved;

        static void ApplyOppUpdateFast()
        {
            if (!ShortcutOn("oppupdatefast") && !ShortcutOn("questgonefinal") && !ShortcutOn("questchainwait")) return;  // the last two: QuestEnd.cs (docs/12667)
            sOufRemoved = typeof(OpportunityManager).GetField("mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sOufRemoved == null) { PatchCounters()[kOufErrors]++; return; }
            Patch(typeof(OpportunityManager), "UpdateOpportunities", Type.EmptyTypes, typeof(OufHook), "UpdHook", "UpdOrig");
        }

        // Pure (also used by the check): EA's body does nothing but UpdateRejectedOpportunities when both are empty.
        internal static bool OufFast(int opportunities, int removedDuringTravel, bool haveHistory) { return opportunities == 0 && removedDuringTravel == 0 && haveHistory; }

        public class OufHook
        {
            public void UpdHook()
            {
                OpportunityManager m = (OpportunityManager)(object)this;
                long cut = 0;  // a number, no class of ours: EA's body can wait at its window (docs/51 section 873)
                try { cut = QgfBefore(m); }  // QuestEnd.cs (docs/12667): questgonefinal, questchainwait
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kQgf + 2]++; }
                try
                {
                    UpdHook_v037();
                    if (cut != 0)
                    {
                        try { QcwAfter(m, cut); }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kQcw + 2]++; }
                    }
                }
                finally { SaveHold.Drop(cut); }
                try { QcwOffer(m); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kQcw + 2]++; }
            }
            public void UpdHook_v037()
            {
                OpportunityHistory h = null;
                bool fast = false;
                try
                {
                    object self = this;
                    OpportunityManager m = (OpportunityManager)self;
                    if (m.Count == 0)
                    {
                        List<Opportunity> rem = sOufRemoved.GetValue(m) as List<Opportunity>;
                        Sim a = m.Actor;
                        h = a != null && a.SimDescription != null ? a.SimDescription.OpportunityHistory : null;
                        fast = rem != null && OufFast(m.Count, rem.Count, h != null);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOufErrors]++; fast = false; }
                if (!fast) { UpdOrig(); return; }
                if (!ShortcutOn("oppupdatefast")) { PatchCounters()[kOufWould]++; UpdOrig(); return; }
                PatchCounters()[kOufFast]++;
                h.UpdateRejectedOpportunities();
            }
            public void UpdOrig() { } // receives OpportunityManager.UpdateOpportunities's body
        }
    }
}
