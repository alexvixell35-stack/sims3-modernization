using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12695. Two bugs of EA, each with its switch, ON by default. No tuning change, nothing new in a save.
    //   moveboat   [122810-122812] the family moves to another town and its boat is still moored at a port: EA pockets only the reserved car
    //   prankside  [122820-122822] a prank at work goes wrong and EA hands over victim and prankster in the wrong order
    // Also here: FreeWillOff [122841], asked by our own bathroomwait (BathroomWait.cs; failed passes [122842]), showerpee (ShowerShare.cs) and facilitychain (FacilityPlan.cs).
    public static partial class Fixes
    {
        const int kLbf = 122810, kPks = 122820, kFwoDone = 122841, kFwoErrors = 122842;

        static readonly CommodityTypes[] sPksOneSided = { CommodityTypes.Insulting, CommodityTypes.Creepy, CommodityTypes.Awkward, CommodityTypes.Boring };

        static void ApplyLeftBoat()
        {
            Patch(typeof(HouseholdContents), "CreateInventories", Type.EmptyTypes, typeof(LbfPackHook), "PackHook", "PackOrig");
            Patch(typeof(Relationship), "UpdateSTCFromOutsideConversation", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(CommodityTypes), typeof(float) }, typeof(LbfStcHook), "StcHook", "StcOrig");
            Patch(typeof(Business.PlayPrankOnCoworker), "PerformPrank", new Type[] { typeof(Business) }, typeof(LbfPrankHook), "PrankHook", "PrankOrig");
        }

        // The player has free will at its lowest setting, or off for the selected Sim. Only the two settings: a Sim at work on a lot may still take
        // a shower in place of an accident.
        static bool FreeWillOff(Sim s)
        {
            return s != null && s.IsSelectable
                && (AutonomyRestrictions.GetLevel(s.IsHuman) < AutonomyLevel.Two || (AutonomyRestrictions.sDisableAutonomyForSelectedSim && s.IsActiveSim));
        }

        // ---- moveboat ----

        // Only for the played family's move to another town; a trip and the library use the same EA method.
        static void LbfFamily(Household h)
        {
            if (!GameStates.IsMovingWorlds || h == null || h != Household.ActiveHousehold || h.LotHome == null) return;
            foreach (SimDescription d in h.AllSimDescriptions) if (d != null) LbfPocket(d.CreatedSim, h.LotHome, true);
            foreach (SimDescription d in h.AllSimDescriptions) if (d != null) LbfPocket(d.CreatedSim, h.LotHome, false);
        }

        static void LbfPocket(Sim s, Lot home, bool reserved)
        {
            int[] c = PatchCounters();
            try
            {
                // IsNPC: EA's Inventory.TryToAdd destroys what such a Sim gets
                if (s == null || s.HasBeenDestroyed || s.IsNPC || s.Inventory == null) return;
                BoatOwnable b = (reserved ? (object)s.GetReservedBoat() : s.GetPreferredBoat()) as BoatOwnable;
                if (b == null || !LbfLeft(b, home) || !s.Inventory.CanAdd(b)) return;
                if (!ShortcutOn("moveboat")) { c[kLbf]++; return; }
                MooringPost post = b.Parent as MooringPost;
                if (post != null) { b.UnParent(); post.UnReserveSpot(b); }
                b.Park(null, s);  // EA's own way into the pocket, as for a mover who sits in his boat
                if (s.Inventory.Contains(b))
                {
                    if (reserved) s.SetReservedBoat(null);
                    c[kLbf + 1]++;
                    return;
                }
                c[kLbf + 2]++;
                if (post != null) post.ParkVehicle(b, false);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLbf + 2]++; }
        }

        // The family's own boat, out in the world, empty. What is on the home lot is packed or sold with the house.
        static bool LbfLeft(BoatOwnable b, Lot home)
        {
            if (b.HasBeenDestroyed || b.GeneratedOwnableForNpc || b.GetOwnerLot() != home || b.InInventory || !b.InWorld || b.HasAnyOccupants()) return false;
            return b.LotCurrent != home && (b.Parent == null || b.Parent.LotCurrent != home);
        }

        public class LbfPackHook
        {
            public void PackHook()
            {
                LbfFamily(((HouseholdContents)(object)this).Household);
                PackOrig();
            }
            public void PackOrig() { } // receives HouseholdContents.CreateInventories
        }

        // ---- prankside ----

        static SimDescription sPksDoer, sPksVictim;  // set while EA's PerformPrank runs

        // EA wants the doer first and hands over the victim first. Turned round inside the call, so the relationship, the event of the insult and the
        // gossip made from it all name the prankster. Funny and Steamed have no side.
        static bool PksTurned(SimDescription perceived, SimDescription perceiving, CommodityTypes what)
        {
            return sPksDoer != null && perceived == sPksVictim && perceiving == sPksDoer && Array.IndexOf(sPksOneSided, what) >= 0;
        }

        public class LbfPrankHook
        {
            public void PrankHook(Business b)
            {
                SimDescription wasDoer = sPksDoer, wasVictim = sPksVictim;
                sPksDoer = b.SimConspiringPrank;
                sPksVictim = b.SimAffectedByPrank;
                try { PrankOrig(b); }
                finally { sPksDoer = wasDoer; sPksVictim = wasVictim; }
            }
            public void PrankOrig(Business b) { } // receives Business.PlayPrankOnCoworker.PerformPrank
        }

        // The overload with descriptions: the one with Sims calls it, and is small enough to be inlined.
        public class LbfStcHook
        {
            public void StcHook(SimDescription perceived, SimDescription perceiving, CommodityTypes what, float amount)
            {
                if (!PksTurned(perceived, perceiving, what)) { StcOrig(perceived, perceiving, what, amount); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("prankside")) { c[kPks]++; StcOrig(perceived, perceiving, what, amount); return; }
                StcOrig(perceiving, perceived, what, amount);
                c[((Relationship)(object)this).STC.PerceivedSim == perceiving ? kPks + 1 : kPks + 2]++;
            }
            public void StcOrig(SimDescription perceived, SimDescription perceiving, CommodityTypes what, float amount) { } // receives Relationship.UpdateSTCFromOutsideConversation
        }
    }
}
