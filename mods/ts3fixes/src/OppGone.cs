using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oppgone (docs/12599, on): an opportunity whose building is missing ends properly. [verified, decompiled] Opportunity.Cleanup calls a method of the target
    // building without looking whether there is one. After a trip UpdateOpportunities ends the opportunities whose giver or target was not found: it calls OnTargetDeleted
    // and takes the entry off its list only afterwards. With no building that throws, the entry stays, and the same happens at every update of that Sim.
    // Fix: with no building there is nothing to take off it, so EA's clean-up runs without that step. Any other error of the clean-up no longer keeps the entry either.
    // Counters [120817] would (switch off) / [120818] ended without a building / [120819] errors.
    public static partial class Fixes
    {
        const int kOgSlot = 120817;

        static void ApplyOppGone()
        {
            Patch(typeof(Opportunity), "OnTargetDeleted", Type.EmptyTypes, typeof(OgHook), "GoneHook", "GoneOrig");
            Patch(typeof(Opportunity), "OnCanceled", new Type[] { typeof(bool), typeof(bool) }, typeof(OgHook), "CancelHook", "CancelOrig");
        }

        // true: this opportunity should have a building, and has none
        static bool OgNoBuilding(Opportunity op)
        {
            OpportunityTargetTypes t = op.TargetType;
            return (t == OpportunityTargetTypes.RabbitHole || t == OpportunityTargetTypes.RabbitHoleForGig || t == OpportunityTargetTypes.RabbitHoleWithUserChosenPet) && !(op.TargetObject is RabbitHole);
        }

        public class OgHook
        {
            public void GoneHook()
            {
                Opportunity op = (Opportunity)(object)this;
                bool none = OgNoBuilding(op);
                if (!ShortcutOn("oppgone")) { if (none) PatchCounters()[kOgSlot]++; GoneOrig(); return; }
                OpportunityTargetTypes was = op.TargetType;
                try
                {
                    if (none) { op.TargetType = OpportunityTargetTypes.Undefined; PatchCounters()[kOgSlot + 1]++; }
                    GoneOrig();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOgSlot + 2]++; }
                finally { op.TargetType = was; }
            }

            public void GoneOrig() { } // receives Opportunity.OnTargetDeleted

            public void CancelHook(bool clearProtected, bool canceledByPlayer)
            {
                Opportunity op = (Opportunity)(object)this;
                if (!OgNoBuilding(op)) { CancelOrig(clearProtected, canceledByPlayer); return; }
                if (!ShortcutOn("oppgone")) { PatchCounters()[kOgSlot]++; CancelOrig(clearProtected, canceledByPlayer); return; }
                OpportunityTargetTypes was = op.TargetType;
                op.TargetType = OpportunityTargetTypes.Undefined;
                PatchCounters()[kOgSlot + 1]++;
                try { CancelOrig(clearProtected, canceledByPlayer); }
                finally { op.TargetType = was; }
            }

            public void CancelOrig(bool clearProtected, bool canceledByPlayer) { } // receives Opportunity.OnCanceled
        }
    }
}
