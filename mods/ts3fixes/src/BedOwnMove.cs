using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two bed ownership fixes (docs/6002), each behind its own switch, both ON by default (EA bug fixes, EA intent):
    //
    // bedownmove (kBedOwnMove) [verified, decompiled]: beds, charging stations and pet bowls give up their owner on
    //   HouseholdSimsChanged(kSimRemoved). A whole-household move (Lot.MoveOut, Household.SetLot) fires no such event, so
    //   BedData.Owner and Sim.Bed keep pointing at the old lot. The movers' other beds then score
    //   kAutonomyScoreMultiplierForBedAwayFromOwnedBed (0.01) until the player orders each Sim to bed, and an autonomous Sim
    //   of the next family may not use a bed whose parts all have another owner. EA does clear them for one kind of move
    //   (LotManager.OnMovedInVacationWorld, from a base camp). Fix: after EA's Lot.MoveIn (not on load) the lot's objects drop
    //   owners who do not live there, and the lots of the movers' old beds drop those movers, through EA's own
    //   RelinquishOwnership. At world load the same test runs on every residential lot, for owners who left before the fix or
    //   while not instantiated (no event then), and only when the Sim surely lives elsewhere (BomGone). It also gives charging
    //   stations back the event EA subscribes in ClaimOwnership only (Bed and PetBowl re-subscribe in OnStartup).
    //   Residents keep their beds. A service Sim's bed (the butler's) is never touched.
    //   Counters [49640] would, [49641] fixed, [49642] errors, [49643] of the fixed: at world load.
    // bedstartnull (kBedStartNull) [verified]: Bed.OnStartup subscribes through Owner.Household with no null test (PetBowl
    //   .OnStartup and Bed.Dispose have it), so an owner with no household throws there on every load and the parts after it
    //   are not subscribed. Fix: such an owner is hidden from EA's body and put back after it; bedownmove decides who gives up
    //   a bed. Counters [49644] would, [49645] fixed, [49646] errors.
    //
    // No tuning value changes, no Sim is moved, no player order is touched. Both apply to all Sims (EA bug fixes, docs/1024).
    // Checks: BedOwnMoveChecks.cs.
    public static partial class Fixes
    {
        const int kBomWould = 49640, kBomFixed = 49641, kBomErrors = 49642, kBomLoad = 49643;
        const int kBsnWould = 49644, kBsnFixed = 49645, kBsnErrors = 49646;
        static bool sBomHooked;

        static void ApplyBedOwnMove()
        {
            if (ShortcutOn("bedownmove") && !sBomHooked)
            {
                sBomHooked = true;
                Patch(typeof(Lot), "MoveIn", new Type[] { typeof(Household), typeof(bool) }, typeof(BomHook), "MoveInHook", "MoveInOrig");
                World.OnWorldLoadFinishedEventHandler += delegate { BomWorldLoad(); };
            }
            if (ShortcutOn("bedstartnull"))
                Patch(typeof(Bed), "OnStartup", Type.EmptyTypes, typeof(BsnHook), "StartHook", "StartOrig");
        }

        // Pure: did this owner leave the lot? member: listed in the lot's household; livesHere: the lot is the Sim's (virtual)
        // home; keep: a service Sim, or not decidable; load: the world-load pass, which needs proof of another home or of
        // another family on the lot.
        internal static bool BomGone(bool member, bool livesHere, bool keep, bool load, bool otherFamily, bool otherHome)
        {
            if (member || livesHere || keep) return false;
            return !load || otherFamily || otherHome;
        }

        // Pure: does EA's OnStartup throw on this owner?
        internal static bool BsnHides(bool hasOwner, bool hasHousehold) { return hasOwner && !hasHousehold; }

        static bool BomOwnerGone(Sim owner, Lot lot, bool load)
        {
            SimDescription d = owner.SimDescription;
            bool member = false;
            Household h = lot.Household;
            if (d != null && h != null)
                foreach (SimDescription m in h.AllSimDescriptions)
                    if (m != null && m.SimDescriptionId == d.SimDescriptionId) { member = true; break; }
            Lot home = d != null ? d.LotHome : null;
            bool lives = d != null && (home == lot || d.VirtualLotHome == lot);
            // away: the active family on a trip, whose home lot is not settled during the load
            bool away = load && d != null && d.Household != null && d.Household == Household.ActiveHousehold && GameUtils.IsOnVacation();
            return BomGone(member, lives, owner.Service != null || (load && d == null) || away, load, h != null, home != null);
        }

        // Owners on this lot that left it; only: restrict to members of this household (null: anyone).
        static void BomSweep(Lot lot, Household only, bool load)
        {
            int[] c = PatchCounters();
            if (lot == null || lot.IsWorldLot || !lot.IsResidentialLot || (load && lot.IsBaseCampLotType)) return;
            bool on = ShortcutOn("bedownmove");
            foreach (Bed b in lot.GetObjects<Bed>())
                foreach (Sim s in BomGoneOwners(b.PartComp != null ? b.PartComp.PartDataList : null, lot, only, load))
                {
                    if (!on) { c[kBomWould]++; continue; }
                    b.RelinquishOwnership(s, s.Household);
                    BomDone(c, load);
                }
            foreach (BotChargingStation b in lot.GetObjects<BotChargingStation>())
            {
                foreach (Sim s in BomGoneOwners(b.PartComp != null ? b.PartComp.PartDataList : null, lot, only, load))
                {
                    if (!on) { c[kBomWould]++; continue; }
                    b.RelinquishOwnership(s, s.Household);
                    BomDone(c, load);
                }
                if (load && on) BomResubscribe(b);
            }
            foreach (PetBowl b in lot.GetObjects<PetBowl>())
            {
                Sim s = b.Owner;
                if (s == null || (only != null && s.Household != only) || !BomOwnerGone(s, lot, load)) continue;
                if (!on) { c[kBomWould]++; continue; }
                b.RelinquishOwnership(s);
                BomDone(c, load);
            }
        }

        static void BomDone(int[] c, bool load)
        {
            c[kBomFixed]++;
            if (load) c[kBomLoad]++;
        }

        static List<Sim> BomGoneOwners(Dictionary<Sims3.Gameplay.ObjectComponents.PartArea, BedData> parts, Lot lot, Household only, bool load)
        {
            List<Sim> r = new List<Sim>();
            if (parts == null) return r;
            foreach (BedData part in parts.Values)
            {
                Sim s = part != null ? part.Owner : null;
                if (s == null || r.Contains(s) || (only != null && s.Household != only)) continue;
                if (BomOwnerGone(s, lot, load)) r.Add(s);
            }
            return r;
        }

        static void BomResubscribe(BotChargingStation b)
        {
            if (b.PartComp == null) return;
            foreach (BedData part in b.PartComp.PartDataList.Values)
            {
                Household h = part != null && part.Owner != null ? part.Owner.Household : null;
                if (h == null) continue;
                h.HouseholdSimsChanged -= b.HouseholdSimsChanged;  // never doubled
                h.HouseholdSimsChanged += b.HouseholdSimsChanged;
            }
        }

        static void BomAfterMove(Lot lot, Household h)
        {
            try
            {
                BomSweep(lot, null, false);
                if (h == null) return;
                List<Lot> old = new List<Lot>();
                foreach (Sim s in h.AllActors)
                {
                    Lot l = s != null && s.Bed != null ? s.Bed.LotCurrent : null;
                    if (l != null && l != lot && !old.Contains(l)) old.Add(l);
                }
                foreach (Lot l in old) BomSweep(l, h, false);
                if (!ShortcutOn("bedownmove")) return;
                // a Sim.Bed whose part has another owner by now (EA's OnMovedInVacationWorld call)
                foreach (Sim s in h.AllActors)
                {
                    IBed b = s != null ? s.Bed as IBed : null;
                    if (b != null && !b.IsTent && b.LotCurrent != null && b.LotCurrent != lot && b.LotCurrent.IsResidentialLot) b.RelinquishOwnership(s, h);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBomErrors]++; }
        }

        static void BomWorldLoad()
        {
            foreach (Lot lot in LotManager.AllLots)
            {
                try { BomSweep(lot, null, true); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBomErrors]++; }
            }
        }

        public class BomHook
        {
            public void MoveInHook(Household household, bool bOnLoad)
            {
                MoveInOrig(household, bOnLoad);
                if (!bOnLoad) BomAfterMove((Lot)(object)this, household);
            }
            public void MoveInOrig(Household household, bool bOnLoad) { }  // receives Lot.MoveIn(Household,bool)'s body, or doorlockowner's swap of it
        }

        public class BsnHook
        {
            public void StartHook()
            {
                int[] c = PatchCounters();
                Bed b = (Bed)(object)this;
                List<BedData> hidden = null;
                List<Sim> owners = null;
                try
                {
                    // the part component is added by EA's body on some beds; owners are in it only after a load or a claim
                    if (b.PartComp != null)
                        foreach (BedData part in b.PartComp.PartDataList.Values)
                        {
                                        Sim s = part != null ? part.Owner : null;
                            if (s != null && s.Service != null && s.Service.ServiceType == ServiceType.Butler) continue;  // EA skips these
                            if (!BsnHides(s != null, s != null && s.Household != null)) continue;
                            if (!ShortcutOn("bedstartnull")) { c[kBsnWould]++; continue; }
                            if (hidden == null) { hidden = new List<BedData>(); owners = new List<Sim>(); }
                            hidden.Add(part);
                            owners.Add(s);
                            part.Owner = null;
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBsnErrors]++; }
                try { StartOrig(); }
                finally
                {
                    if (hidden != null)
                        for (int i = 0; i < hidden.Count; i++) { hidden[i].Owner = owners[i]; c[kBsnFixed]++; }
                }
            }
            public void StartOrig() { }
        }
    }
}
