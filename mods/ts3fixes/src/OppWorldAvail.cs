using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oppworldavail (tuning kOppWorldAvail, ON by default: opportunities the world rule refuses are no longer offered; docs/3504).
    //
    // [verified, decompiled OpportunityManager.AddOpportunityNow(6 args), Opportunity.IsAvailable, EventOpportunity.IsEligible,
    // OpportunityManager.IsOpportunityAvailable / GetRandomOpportunityForSim, OpportunityCall] AddOpportunityNow refuses an
    // opportunity whose TargetWorldRequired is SunsetValley (= the Sim's home world) when the current world is not the Sim's
    // home, or names another exact world. Opportunity.IsAvailable has no such test, and every candidate path trusts it: the
    // career event roll (EventOpportunity.IsEligible -> IsOpportunityAvailable), the phone pick, the job board, PrivateEye
    // cases, rabbit-hole and skill hand-outs. Shipped data: 66 Skill (home world) and 2 Skill (FutureWorld) phone
    // opportunities, 80 + 11 career event opportunities. Away from home (Oasis Landing, a vacation world) a call is placed and
    // charged and ends refused, a career day's event is used up with nothing shown, and a job board pick is wasted.
    // Fix: a swap of Opportunity.IsAvailable (installed only when on at load) that applies AddOpportunityNow's world rule
    // first (it is also the cheapest test) and then runs EA's body. Overrides that call base.IsAvailable
    // (LocationBasedPetOpportunity, StayLateOpportunity) get it too. Same outcome as AddOpportunityNow, earlier.
    //
    // Counters: [34632] would (a world-refused opportunity reported available, runtime switch off), [34633] refused early,
    // [34634] errors. 34635-34639 spare. Check: OppWorldAvailChecks.cs.
    public static partial class Fixes
    {
        const int kOwaWould = 34632, kOwaRefused = 34633, kOwaErrors = 34634;

        static void ApplyOppWorldAvail()
        {
            if (!ShortcutOn("oppworldavail")) return;
            Patch(typeof(Opportunity), "IsAvailable", new Type[] { typeof(Sim) }, typeof(OwaHook), "AvailHook", "AvailOrig");
        }

        // Pure (also used by the check): AddOpportunityNow's world rule. True = refused.
        internal static bool OwaRefused(WorldName required, WorldName home, WorldName current)
        {
            if (required == WorldName.Undefined) return false;
            if (required == WorldName.SunsetValley) return home != current;
            return required != current;
        }

        public class OwaHook
        {
            public bool AvailHook(Sim s)
            {
                bool refused = false;
                try
                {
                    object self = this;
                    Opportunity o = (Opportunity)self;
                    if (s != null && s.SimDescription != null) refused = OwaRefused(o.TargetWorldRequired, s.SimDescription.HomeWorld, GameUtils.GetCurrentWorld());
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOwaErrors]++; }
                if (!refused) return AvailOrig(s);
                if (!ShortcutOn("oppworldavail")) { bool r = AvailOrig(s); if (r) PatchCounters()[kOwaWould]++; return r; }
                PatchCounters()[kOwaRefused]++;
                return false;
            }
            public bool AvailOrig(Sim s) { return false; } // receives Opportunity.IsAvailable's body
        }
    }
}
