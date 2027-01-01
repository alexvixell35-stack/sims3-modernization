using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.TimeTravel;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Four EA bugs around the free parents' vacation (docs/12715), all ON by default. No tuning change, nothing new in a save. The vacation itself: docs/210, EaVacation.cs.
    //   heirsstay: SimDescription.CreatedSim = null reports "a Sim was removed" to the household although only the body is gone (boarding school, the vacation). FutureDescendantService
    //     then drops the descendants of that Sim, and the next trip to the future makes strangers. Here it does so only for a Sim who is no longer a member. Every real way out
    //     (Household.Remove on a move or a death, the moving screen) takes the Sim off the member list before it reports.
    //   firevacation: the firefighter's work alarm makes a new body for a job owner without one, also on the vacation. Here it does nothing then. And an adult who already has a body when the
    //     trip ends gets what the taxi took from the pockets; EA's return skips such a Sim and then forgets the things. When that leaves nobody to drive home, the trip is ended here.
    //   roommatevacation: NPC roommates count as parents. Here they are not taken along, and alone they are no reason for an offer.
    //   partyvacation: EA asks only children whether they host a party. Here an adult host holds the offer back too; the household's alarm asks again later.
    public static partial class Fixes
    {
        const int kPawHeirs = 123470;  // families kept: would (off) / done (on) / errors
        const int kPawFire = 123480;   // bodies made on the vacation, pockets lost, trips that never end: would (off) / done (on) / errors
        const int kPawRoom = 123490;   // roommates taken along or counted as parents: would (off) / done (on) / errors
        const int kPawParty = 123500;  // offers during or before a parent's party: would (off) / done (on) / errors
        static readonly FieldInfo sPawHeirs = typeof(FutureDescendantService).GetField("sPersistableData", kStaticAll);

        static void ApplyParentsAway()
        {
            Patch(typeof(FutureDescendantService), "HouseholdSimRemoved", typeof(PawHeirHook), "RemovedHook", "RemovedOrig");
            Patch(typeof(ActiveFireFighter), "RegularWorkDayGoToWorkHandle", typeof(PawFireHook), "WorkHook", "WorkOrig");
            if (sVacBack != null) Patch(sVacBack, "BringAdultsBackToWorld", typeof(PawTripHook), "BackHook", "BackOrig");
            else AppliedLog().Add("firevacation: not found: ParentsLeavingTownSituation.ParentsAreBack");
            Patch(typeof(ParentsLeavingTownSituation), "CleanUp", typeof(PawTripHook), "CleanUpHook", "CleanUpOrig");
            Patch(typeof(ParentsLeavingTownSituation), "HouseholdContainsValidTeenAndAdults", typeof(PawOfferHook), "OfferHook", "OfferOrig");
            Patch(typeof(ParentsLeavingTownSituation), "TryGetAdultsAndTeens", typeof(PawOfferHook), "AdultsHook", "AdultsOrig");
        }

        // ---- heirsstay ----

        // How many families of the future start from this Sim: those EA drops with it. An ancestor further up only loses a map entry, which EA builds again.
        static int PawFamilies(SimDescription d)
        {
            object data = sPawHeirs == null ? null : sPawHeirs.GetValue(null);
            FieldInfo f = data == null ? null : data.GetType().GetField("ActiveDescendantHouseholdsInfo", kInstAll);
            IList l = f == null ? null : f.GetValue(data) as IList;
            int n = 0;
            if (l != null)
                foreach (object o in l)
                {
                    FutureDescendantService.FutureDescendantHouseholdInfo i = o as FutureDescendantService.FutureDescendantHouseholdInfo;
                    if (i != null && i.IsSimAProgenitor(d.SimDescriptionId)) n++;
                }
            return n;
        }

        // Only the body is gone: the Sim is still in the family.
        static bool PawOnlyAway(SimDescription d)
        {
            return d != null && d.CreatedSim == null && d.Household != null && d.Household.Contains(d);
        }

        public class PawHeirHook
        {
            public void RemovedHook(SimDescription memberSimDesc)
            {
                bool stays = false;
                try
                {
                    if (!GameStates.IsTravelling && PawOnlyAway(memberSimDesc))
                    {
                        stays = ShortcutOn("heirsstay");
                        if (PawFamilies(memberSimDesc) > 0) PatchCounters()[stays ? kPawHeirs + 1 : kPawHeirs]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPawHeirs + 2]++; }
                if (!stays) RemovedOrig(memberSimDesc);
            }
            public void RemovedOrig(SimDescription memberSimDesc) { } // receives FutureDescendantService.HouseholdSimRemoved
        }

        // ---- firevacation ----

        public class PawFireHook
        {
            public void WorkHook()
            {
                ActiveFireFighter job = (object)this as ActiveFireFighter; // `this` is really one
                SimDescription d = job == null ? null : job.OwnerDescription;
                if (d != null && d.CreatedSim == null && ParentsLeavingTownSituation.IsSimOnFreeVacation(d.SimDescriptionId))
                {
                    bool on = ShortcutOn("firevacation");
                    PatchCounters()[on ? kPawFire + 1 : kPawFire]++;
                    if (on) return;
                }
                WorkOrig();
            }
            public void WorkOrig() { } // receives ActiveFireFighter.RegularWorkDayGoToWorkHandle
        }

        // What the taxi stored for this Sim and nobody has given back yet. An item that is in an inventory again has been given back (vacexitreturn).
        static List<InventoryItem> PawStored(ulong id)
        {
            List<InventoryItem> all, left = new List<InventoryItem>();
            if (ParentsLeavingTownSituation.sAdultsInventories.TryGetValue(id, out all) && all != null)
                foreach (InventoryItem i in all)
                    if (i != null && i.Object != null && !i.Object.HasBeenDestroyed && !i.Object.InInventory) left.Add(i);
            return left;
        }

        // Every new body comes with a phone of its own, and EA allows one phone of any kind (Sim.GivePhoneOfType). The stored one is kept, unless the Sim is using the new one right now.
        static void PawOnePhone(Sim s, List<InventoryItem> things)
        {
            IPhoneCell held = s.Inventory.Find<IPhoneCell>();
            if (held == null) return;
            for (int i = things.Count - 1; i >= 0; i--)
            {
                if (!(things[i].Object is IPhoneCell)) continue;
                if (!held.InUse)
                {
                    s.Inventory.RemoveByForce(held);
                    held.Destroy();
                    return;
                }
                things[i].Object.Destroy();
                things.RemoveAt(i);
            }
        }

        // The stored pockets and bot chips of each adult who has a body already. EA's return and vacexitreturn take care of those without one.
        static void PawGive()
        {
            if (ParentsLeavingTownSituation.sAdultsInventories == null) return;
            bool on = ShortcutOn("firevacation");
            foreach (ulong id in VacStoredIds())
            {
                try
                {
                    SimDescription d = SimDescription.Find(id);
                    Sim s = d == null ? null : d.CreatedSim;
                    if (s == null || s.HasBeenDestroyed || s.Inventory == null) continue;
                    List<InventoryItem> things = PawStored(id);
                    List<TraitChip> chips = null, missing = new List<TraitChip>();
                    if (s.IsEP11Bot && ParentsLeavingTownSituation.sAdultBotsTraitChips != null) ParentsLeavingTownSituation.sAdultBotsTraitChips.TryGetValue(id, out chips);
                    if (chips != null && d.TraitChipManager != null)
                        foreach (TraitChip c in chips) if (c != null && !d.TraitChipManager.HasElement((ulong)c.TraitChipName)) missing.Add(c);
                    if (things.Count == 0 && missing.Count == 0) continue;
                    PatchCounters()[on ? kPawFire + 1 : kPawFire]++;
                    if (!on) continue;
                    ParentsLeavingTownSituation.sAdultsInventories[id] = null;
                    PawOnePhone(s, things);
                    s.Inventory.RestoreInventoryFromList(things);
                    foreach (TraitChip c in missing) d.TraitChipManager.AddTraitChip(c, c.TraitChipSlot);
                    ShortcutLog("firevacation: " + d.FullName + " was in town already and got the things back: " + things.Count);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PatchCounters()[kPawFire + 2]++; ShortcutLog("firevacation: " + e.GetType().Name + " " + e.Message); }
            }
        }

        // How many adults EA's return makes a body for (its own rule). A helper of its own: the return may wait, and no list walk may be open in the hook then.
        static int PawStillAway()
        {
            int n = 0;
            foreach (ulong id in VacStoredIds())
            {
                SimDescription d = SimDescription.Find(id);
                if (d == null || d.CreatedSim != null) continue;
                if (d.IsEP11Bot && (ParentsLeavingTownSituation.sAdultBotsTraitChips == null || !ParentsLeavingTownSituation.sAdultBotsTraitChips.ContainsKey(id))) continue;
                n++;
            }
            return n;
        }

        public class PawTripHook
        {
            public void BackHook()
            {
                ChildSituation<ParentsLeavingTownSituation> c = (object)this as ChildSituation<ParentsLeavingTownSituation>; // `this` is really a ParentsAreBack
                ParentsLeavingTownSituation s = c == null ? null : c.Parent;
                PawGive();
                int away = PawStillAway();
                BackOrig();
                if (away > 0 || s == null || s.SituationExited) return;
                // nobody drives home, and only the way home ends the trip
                bool on = ShortcutOn("firevacation");
                PatchCounters()[on ? kPawFire + 1 : kPawFire]++;
                if (on) s.Exit();
            }
            public void BackOrig() { } // receives ParentsAreBack.BringAdultsBackToWorld

            public void CleanUpHook()
            {
                // the trip ends in another way (a reset): the same things are about to be forgotten
                if (!sVacQuitting && !GameStates.IsTravelling && !((ParentsLeavingTownSituation)(object)this).ParentsAreGettingPickedUp) PawGive();
                CleanUpOrig();
            }
            public void CleanUpOrig() { } // receives ParentsLeavingTownSituation.CleanUp
        }

        // ---- roommatevacation, partyvacation ----

        static bool PawRoommate(Sim s) { return s != null && Household.RoommateManager != null && Household.RoommateManager.IsNPCRoommate(s); }

        static bool PawParent(Sim s) { return s != null && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && !PawRoommate(s); }

        // A party (or a visit of foreign friends) this Sim has planned or is giving.
        static bool PawHosts(Sim s)
        {
            foreach (Situation i in s.Autonomy.SituationComponent.Situations)
            {
                HostedSituation h = i as HostedSituation;
                if (h != null && h.Host == s && !h.SituationExited) return true;
            }
            return false;
        }

        // True: no offer. One count for each time the game asks (also for a teen's wish that the parents leave).
        static bool PawHold(Household household)
        {
            bool parents = false, hosts = false;
            foreach (Sim s in household.Sims)
            {
                if (!PawParent(s)) continue;
                parents = true;
                if (PawHosts(s)) hosts = true;
            }
            int[] c = PatchCounters();
            if (!parents)
            {
                if (ShortcutOn("roommatevacation")) { c[kPawRoom + 1]++; return true; }
                c[kPawRoom]++;
            }
            if (!hosts) return false;
            if (ShortcutOn("partyvacation")) { c[kPawParty + 1]++; return true; }
            c[kPawParty]++;
            return false;
        }

        public class PawOfferHook
        {
            public static bool OfferHook(Household household)
            {
                if (!OfferOrig(household)) return false;
                try { return !PawHold(household); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPawParty + 2]++; return true; }
            }
            public static bool OfferOrig(Household household) { return false; } // receives ParentsLeavingTownSituation.HouseholdContainsValidTeenAndAdults

            public static bool AdultsHook(Household household, out List<Sim> teens, out List<Sim> adults)
            {
                if (!AdultsOrig(household, out teens, out adults)) return false;
                try
                {
                    bool on = ShortcutOn("roommatevacation");
                    List<Sim> parents = new List<Sim>();
                    foreach (Sim s in adults) if (!PawRoommate(s)) parents.Add(s);
                    if (parents.Count == adults.Count) return true;
                    PatchCounters()[on ? kPawRoom + 1 : kPawRoom]++;
                    if (!on) return true;
                    adults = parents;
                    if (parents.Count > 0) return true;
                    teens = null;
                    adults = null;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPawRoom + 2]++; return true; }
            }
            public static bool AdultsOrig(Household household, out List<Sim> teens, out List<Sim> adults) { teens = null; adults = null; return false; } // receives TryGetAdultsAndTeens
        }
    }
}
