using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A ride that is paid takes place (docs/12253). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   spacesimpay [115280-115282] ON  the space simulator on a lot without a household (community lot, empty house) takes the fee and gives the ride
    public static partial class Fixes
    {
        const int kSprdPay = 115280;
        static FieldInfo sSprdCost;

        static void ApplySpaceRidePay()
        {
            if (!ShortcutOn("spacesimpay")) return;
            sSprdCost = typeof(SpaceSimulator).GetField("kCostOfRide", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (sSprdCost == null) { AppliedLog().Add("spacesimpay: not found: SpaceSimulator.kCostOfRide"); return; }
            Patch(typeof(SpaceSimulator), "IsOwnedBy", new Type[] { typeof(Sim) }, typeof(SprdOwnedHook), "OwnedHook", "OwnedOrig");
        }

        // Pure rule (also used by the check): EA's next lines take the fee and then fail, because nobody is there to receive it.
        internal static bool SprdNobody(bool ridesFree, bool lotHasHousehold) { return !ridesFree && !lotHasHousehold; }

        // Who gets the fee when no household lives on the lot: the household that owns it as a property, as EA's own Turnstile looks
        // it up; otherwise nobody, as at EA's mechanical bull.
        static Household SprdOwner(Lot lot)
        {
            if (lot == null) return null;
            foreach (PropertyData p in RealEstateManager.AllPropertiesFromAllHouseholds())
                if (p != null && p.LotId == lot.LotId && p.Owner != null && p.Owner.OwningHousehold != null) return p.Owner.OwningHousehold;
            return null;
        }

        public class SprdOwnedHook
        {
            // EA asks this in Ride.Run and RideWith.Run only, right before the payment. "Yes" skips EA's payment, so it is made here first.
            public bool OwnedHook(Sim a)
            {
                bool free = OwnedOrig(a);
                if (free) return true;
                bool paid = false;
                try
                {
                    SpaceSimulator s = (SpaceSimulator)(object)this;
                    Lot lot = s.GetOwnerLot();
                    if (!SprdNobody(free, lot != null && lot.Household != null)) return false;
                    if (!ShortcutOn("spacesimpay")) { PatchCounters()[kSprdPay]++; return false; }
                    int cost = (int)sSprdCost.GetValue(null);
                    Household owner = SprdOwner(lot ?? s.LotCurrent);
                    paid = true;
                    a.ModifyFunds(-cost);
                    if (owner != null) owner.ModifyFamilyFunds(cost);
                    PatchCounters()[kSprdPay + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSprdPay + 2]++; }
                return paid;
            }
            public bool OwnedOrig(Sim a) { return false; }
        }
    }
}
