// docs/12392 section 6: non-household Sims tied to the household. Rule slot of package M: this file is that package's alone.
// Romance, friend, boss and co-worker do not hold: UdTied, RvTied and FsExcl's tie rule are not asked and stay as they are for their callers.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // kPass = no tie that holds, the Sim's own type decides
        internal static OsAnswer OsTiedAsk(Sim s, Lot lot)
        {
            OsAnswer a;
            string tie;
            try { if (OsRideHold(s, lot, out a)) return a; tie = OsTie(s); }
            catch (Exception) { tie = OtherSimsMoverCore.Tie(true, false, false, false, false, false, false, false); }
            if (tie != null) return OsHold(OtherSimsCore.kTied, tie);
            a = new OsAnswer(); a.Type = OtherSimsCore.kNotMine; a.Act = OtherSimsCore.kPass; a.Why = "no tie";
            return a;
        }
        internal static bool OsTiedLeave(Sim s, Lot lot) { return false; }

        // each part is asked by itself: UdTieWhy answers romance before guest and phone, and nothing at all with clouddesimtied off
        static string OsTie(Sim s)
        {
            SimDescription d = s.SimDescription;
            Household hh = Household.ActiveHousehold;
            if (d == null || hh == null) return OtherSimsMoverCore.Tie(true, false, false, false, false, false, false, false);
            return OtherSimsMoverCore.Tie(false, HhLinkedNpc(s, s.CurrentInteraction), OsInSituation(s), TieGuest(s, d, hh), TiePhone(hh),
                OsQueuedOnHousehold(s), FqOppTie(hh, s), OsPregHolds(d));
        }

        static bool OsInSituation(Sim s)
        {
            Situation job = ServiceSituation.FindServiceSituationInvolving(s);
            foreach (Situation x in s.Autonomy.SituationComponent.Situations)
                if (x != null && OtherSimsMoverCore.SituationHolds(x == job, x is GroupInteractionSituation)) return true;
            return job == null && DhKeeps(s);   // a situation that names the Sim without listing it
        }

        static bool OsQueuedOnHousehold(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                Sim t = i == null ? null : i.Target as Sim;
                if (t != null && t != s && IsPlayerSim(t)) return true;
            }
            return false;
        }
    }
}
// mutant: ["situation list skipped","foreach (Situation x in s.Autonomy.SituationComponent.Situations)","foreach (Situation x in new Situation[0])"]
// mutant: ["situation null test inverted","if (x != null && OtherSimsMoverCore","if (x == null && OtherSimsMoverCore"]
// mutant: ["queue list skipped","foreach (InteractionInstance i in s.InteractionQueue.InteractionList)","foreach (InteractionInstance i in new InteractionInstance[0])"]
// mutant: ["queue target read as null","Sim t = i == null ? null : i.Target as Sim;","Sim t = null;"]
// mutant: ["queue target null test inverted","if (t != null && t != s","if (t == null && t != s"]
// mutant: ["no tie answered as leave","a.Act = OtherSimsCore.kPass; a.Why = \"no tie\";","a.Act = OtherSimsCore.kLeave; a.Why = \"no tie\";"]
