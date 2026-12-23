using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Hunger and care of children (docs/12256). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   socialwarnwho     [115370-115372] ON:  the check after the social worker's warning is about the child or pet that was warned about
    //   teenschoolstarve  [115373-115375] ON:  a teen does not starve during lessons, as EA already has it for an adult at work
    //   socialsecondlook  [115376-115378] OFF: the social worker looks again when he arrives
    public static partial class Fixes
    {
        const int kFedWarn = 115370, kFedSchool = 115373, kFedLook = 115376;
        const BindingFlags kFedAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static FieldInfo FedField(Type t, string name) { return t.GetField(name, kFedAll); }
        static readonly FieldInfo sFedWatch = FedField(typeof(Household), "mbHouseholdUnderSocialServiceWatch"), sFedAlarm = FedField(typeof(Household), "mSocialWorkerTrigger");
        static readonly Type sFedVisit = typeof(SocialWorkerChildAbuseSituation);
        static readonly FieldInfo sFedKids = FedField(sFedVisit, "mChildAndBelowSims"), sFedPets = FedField(sFedVisit, "mPetSims"), sFedCollect = FedField(sFedVisit, "mSimsToCollect"),
            sFedTakeKids = FedField(sFedVisit, "mTakeHousholdKids"), sFedTakePets = FedField(sFedVisit, "mTakeHouseholdPets"), sFedTargeted = FedField(sFedVisit, "mTargetedSimPickup"), sFedIgnore = FedField(sFedVisit, "mIgnoreNegativeFactors");

        static bool FedHave(string sw, params FieldInfo[] all)
        {
            if (Array.IndexOf(all, null) < 0) return true;
            AppliedLog().Add(sw + ": not found: a field of the game");
            return false;
        }

        static void ApplyFeedingCare()
        {
            if (ShortcutOn("socialwarnwho") && FedHave("socialwarnwho", sFedWatch, sFedAlarm)
                && Patch(typeof(Household), "SetSocialWorkerTrigger", new Type[] { typeof(Sim), typeof(CommodityKind) }, typeof(FedWarnHook), "WarnHook", "WarnOrig"))
                Patch(typeof(Household), "TriggerSocialWorkerForChildAbuse", Type.EmptyTypes, typeof(FedCheckHook), "CheckHook", "CheckOrig");
            if (ShortcutOn("teenschoolstarve"))
                Patch(typeof(Motive), "MotiveDistress", new Type[] { typeof(Sim), typeof(CommodityKind) }, typeof(FedSchoolHook), "DistressHook", "DistressOrig");
            if (ShortcutOn("socialsecondlook") && FedHave("socialsecondlook", sFedKids, sFedPets, sFedCollect, sFedTakeKids, sFedTakePets, sFedTargeted, sFedIgnore))
                Patch(typeof(SocialWorkerChildAbuseSituation.RouteToLot), "ScoldAdultAndStartGrabbingKids", new Type[] { sFedVisit }, typeof(FedLookHook), "LookHook", "LookOrig");
        }

        // ---- socialwarnwho ----------------------------------------------------------------------------------------------

        // Who the running warning of a household is about. Not saved: after a load without a record EA's check runs. The alarm and the
        // time tell a record of another save apart.
        class FedWarned { public ulong Who; public AlarmHandle Alarm; public DateAndTime At; }
        static readonly Dictionary<ulong, FedWarned> sFedWarned = new Dictionary<ulong, FedWarned>();

        static bool FedLow(Sim s) { return s != null && !s.HasBeenDestroyed && (s.IsPetBelowSocialWorkerThresholds() || s.IsChildBelowSocialWorkerThresholds()); }

        // The need EA's warning has a text for, by the limits of EA's own test, in EA's order.
        static CommodityKind FedNeed(Sim s)
        {
            bool pet = s.IsPet, day = !pet && DaycareSituation.GetDaycareSituationForChild(s) is DaycareWorkdaySituation;
            float hunger = pet ? Motive.kPetHungerMotiveDistressForSocialWorker : day ? Daycare.kDaycareHungerMotiveDistressForSocialWorker : Motive.kHungerMotiveDistressForSocialWorker;
            float social = pet ? Motive.kPetSocialMotiveDistressForSocialWorker : day ? Daycare.kDaycareSocialMotiveDistressForSocialWorker : Motive.kSocialMotiveDistressForSocialWorker;
            Motive h = s.Motives.GetMotive(CommodityKind.Hunger), c = s.Motives.GetMotive(CommodityKind.Social);
            return h != null && h.Value <= hunger ? CommodityKind.Hunger : c != null && c.Value <= social || pet ? CommodityKind.Social : CommodityKind.Temperature;
        }

        // Somebody below EA's limits who was not warned about, when the one who was warned about is all right again; else null (EA's check).
        static Sim FedOther(Household h)
        {
            FedWarned w;
            if (h == null || !h.IsActive || h.LotHome == null || !sFedWarned.TryGetValue(h.HouseholdId, out w)
                || !w.Alarm.Equals(sFedAlarm.GetValue(h)) || w.At > SimClock.CurrentTime()) return null;
            List<Sim> all = new List<Sim>(h.AllActors);
            DaycareWorkdaySituation d = DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(h.LotHome);
            if (d != null) all.AddRange(d.ChildSims);
            Sim other = null;
            foreach (Sim s in all)
            {
                if (!FedLow(s)) continue;
                if (s.SimDescription.SimDescriptionId == w.Who) return null;
                if (other == null) other = s;
            }
            return other;
        }

        // Swapped onto Household.SetSocialWorkerTrigger: `this` is EA's household.
        public class FedWarnHook
        {
            public void WarnHook(Sim actor, CommodityKind failureCommodity)
            {
                Household h = (Household)(object)this;
                bool was = (bool)sFedWatch.GetValue(h);
                WarnOrig(actor, failureCommodity);
                if (was || actor == null || !(bool)sFedWatch.GetValue(h)) return;
                FedWarned w = new FedWarned();
                w.Who = actor.SimDescription.SimDescriptionId; w.Alarm = (AlarmHandle)sFedAlarm.GetValue(h); w.At = SimClock.CurrentTime();
                sFedWarned[h.HouseholdId] = w;
            }
            public void WarnOrig(Sim actor, CommodityKind failureCommodity) { }
        }

        // Swapped onto Household.TriggerSocialWorkerForChildAbuse.
        public class FedCheckHook
        {
            public void CheckHook()
            {
                Household h = (Household)(object)this;
                Sim other = null;
                try { other = FedOther(h); } catch (Exception) { PatchCounters()[kFedWarn + 2]++; }
                if (other == null) { CheckOrig(); return; }
                if (!ShortcutOn("socialwarnwho")) { PatchCounters()[kFedWarn]++; CheckOrig(); return; }
                // EA's own end of a check, then EA's own warning with EA's own time. A service already on its way: EA warns nobody.
                h.ResetSocialWorkerTrigger();
                h.SetSocialWorkerTrigger(other, FedNeed(other));
                PatchCounters()[kFedWarn + 1]++;
            }
            public void CheckOrig() { }
        }

        // ---- teenschoolstarve -------------------------------------------------------------------------------------------

        // EA lets nobody starve who is at work and inside the building, but asks only for the job (Sim.Occupation); a school is
        // Sim.School. Everything EA tests before that line stays EA's.
        static bool FedAtSchool(Sim s, CommodityKind k)
        {
            if (k != CommodityKind.Hunger && k != CommodityKind.VampireThirst || s == null || s.IsPet || !s.SimDescription.TeenOrAbove || s.School == null) return false;
            if (!s.SimInRabbitHolePosture || !s.School.IsAtWork || s.Occupation != null && s.Occupation.IsAtWork) return false;
            return !s.SimDescription.IsFrankenstein && !s.SimDescription.IsPregnant && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !(s.CurrentInteraction is IPreventsDeath)
                && (s.IsSelectable || !s.SimDescription.IsVampire || !s.LotCurrent.IsCommunityLot);
        }

        public class FedSchoolHook
        {
            public void DistressHook(Sim sim, CommodityKind commodity)
            {
                bool school = false;
                try { school = FedAtSchool(sim, commodity); } catch (Exception) { PatchCounters()[kFedSchool + 2]++; }
                if (school && ShortcutOn("teenschoolstarve")) { PatchCounters()[kFedSchool + 1]++; return; }
                if (school) PatchCounters()[kFedSchool]++;
                DistressOrig(sim, commodity);
            }
            public void DistressOrig(Sim sim, CommodityKind commodity) { }
        }

        // ---- socialsecondlook -------------------------------------------------------------------------------------------

        static bool FedAnyLow(List<Sim> l) { foreach (Sim s in l) if (FedLow(s)) return true; return false; }

        // EA's own question of Init, asked again at the door: one child below a limit is enough for all children, one pet for all pets.
        // True when somebody comes off the list. Left to EA: pick-ups that are no punishment, a home without teens or adults (there
        // EA takes everybody whatever their needs are) and a daycare workday on the lot.
        internal static bool FedLookAgain(SocialWorkerChildAbuseSituation v, Household h, Lot lot, bool act)
        {
            if (v == null || h == null || (bool)sFedTargeted.GetValue(v) || (bool)sFedIgnore.GetValue(v) || lot != null && DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(lot) != null) return false;
            bool grown = false;
            foreach (Sim s in h.Sims) if (s.SimDescription.TeenOrAbove) { grown = true; break; }
            if (!grown) return false;
            List<Sim> kids = (List<Sim>)sFedKids.GetValue(v), pets = (List<Sim>)sFedPets.GetValue(v), collect = (List<Sim>)sFedCollect.GetValue(v);
            bool freeKids = (bool)sFedTakeKids.GetValue(v) && kids.Count > 0 && !FedAnyLow(kids), freePets = (bool)sFedTakePets.GetValue(v) && !FedAnyLow(pets);
            if (!freeKids && !freePets) return false;
            if (!act) return true;
            if (freeKids) { sFedTakeKids.SetValue(v, false); FedRelease(kids, collect); }
            if (freePets) { sFedTakePets.SetValue(v, false); FedRelease(pets, collect); }
            return true;
        }

        // Off the list; EA stopped their aging when he was called, so EA's manager gets them back (it ignores one it has already).
        static void FedRelease(List<Sim> who, List<Sim> collect)
        {
            foreach (Sim s in who)
            {
                if (!collect.Remove(s) || s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                if (d != null && d.IsValidDescription && !d.IsDead && d.AgingEnabled && d.AgingState != null && Sims3.Gameplay.ActorSystems.AgingManager.Singleton != null) Sims3.Gameplay.ActorSystems.AgingManager.Singleton.AddSimDescription(d);
            }
        }

        // EA's IsAdultSimOnLot (protected there).
        static bool FedGrownHere(Lot lot)
        {
            foreach (Sim s in lot.GetObjects<Sim>())
                if (s.Household != null && s.IsHuman && s.SimDescription.TeenOrAbove && s.HouseholdOwnsResidentialLot(lot) && s.LotCurrent == lot
                    && (s.SimDescription.DeathStyle == SimDescription.DeathType.None || s.SimDescription.IsPlayableGhost)) return true;
            return false;
        }

        public class FedLookHook
        {
            public void LookHook(SocialWorkerChildAbuseSituation parent)
            {
                bool on = ShortcutOn("socialsecondlook"), free = false, leave = false;
                try
                {
                    free = parent != null && parent.Lot != null && FedLookAgain(parent, parent.Lot.EffectiveHousehold, parent.Lot, on);
                    if (free && on)  // nobody left to take and nobody at home to scold: EA's method would read the first of an empty list
                        leave = ((List<Sim>)sFedCollect.GetValue(parent)).Count == 0 && !FedGrownHere(parent.Lot);
                }
                catch (Exception) { PatchCounters()[kFedLook + 2]++; }
                if (free) PatchCounters()[on ? kFedLook + 1 : kFedLook]++;
                if (leave) parent.SetState(new SocialWorkerChildAbuseSituation.Leave(parent));
                else LookOrig(parent);
            }
            public void LookOrig(SocialWorkerChildAbuseSituation parent) { }
        }
    }
}
