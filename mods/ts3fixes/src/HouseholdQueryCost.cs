using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;

namespace Ts3Fixes
{
    // Diagnostic (reflect_call Ts3Fixes.Fixes.HouseholdQueryCost, read only): what a "who owns this lot" lookup costs, the way
    // the Alcohol mod (ani_GetDrunk) does it on every kHadADrink (Queries.GetObjects<Household>, then each household's
    // RealEstateManager.FindProperty) against EA's own Household.sHouseholdList. Times 5 runs of each on the selected Sim's
    // lot. Changes no game state.
    public static partial class Fixes
    {
        public static string HouseholdQueryCost()
        {
            Sim s = Sim.ActiveActor;
            Lot lot = s != null ? s.LotCurrent : null;
            if (lot == null) return "householdquerycost: no selected Sim on a lot";
            uint qMin = uint.MaxValue, qMax = 0, lMin = uint.MaxValue, lMax = 0;
            int qn = 0, ln = 0;
            bool qOwner = false, lOwner = false;
            for (int i = 0; i < 5; i++)
            {
                uint t0 = SrcNowUs();
                List<Household> all = new List<Household>(Sims3.Gameplay.Queries.GetObjects<Household>());
                bool found = false;
                foreach (Household h in all)
                    if (h != null && h.RealEstateManager != null && h.RealEstateManager.FindProperty(lot) != null) { found = true; break; }
                uint q = unchecked(SrcNowUs() - t0);
                qn = all.Count; qOwner = found;
                if (q < qMin) qMin = q; if (q > qMax) qMax = q;

                t0 = SrcNowUs();
                found = false;
                int n = 0;
                foreach (Household h in Household.sHouseholdList)
                {
                    n++;
                    if (h != null && h.RealEstateManager != null && h.RealEstateManager.FindProperty(lot) != null) { found = true; break; }
                }
                uint l = unchecked(SrcNowUs() - t0);
                ln = n; lOwner = found;
                if (l < lMin) lMin = l; if (l > lMax) lMax = l;
            }
            return "householdquerycost: lot " + lot.Name + " (" + lot.LotId + "); Queries.GetObjects<Household> + FindProperty: "
                + qMin + "-" + qMax + " us, households " + qn + ", owner found " + qOwner
                + "; Household.sHouseholdList + FindProperty: " + lMin + "-" + lMax + " us, households walked " + ln + " of "
                + Household.sHouseholdList.Count + ", owner found " + lOwner;
        }
    }
}
