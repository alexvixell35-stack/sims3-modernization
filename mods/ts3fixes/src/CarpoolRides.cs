using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // School bus and carpool (docs/9301). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   ridehomeveh     [80030-80032] only a Sim who can really drive home himself is left off the bus or carpool home
    //   teenjobcarpool  [80033-80035] the carpool to a part-time job dresses a teen for work and never calls in sick at school
    //   schoolbusskip   [80036-80038] a student who would skip the school bus does not end the ride for everybody
    public static partial class Fixes
    {
        const int kCprHome = 80030, kCprTeen = 80033, kCprSkip = 80036;
        const BindingFlags kCprAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CprDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CprTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CprDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CprHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sCprPickUp = typeof(CarpoolManager.GetInCarpool).GetField("mbIsPickUp", kCprAll);
        static readonly Type sCprRideType = typeof(CarpoolManager.CarpoolData).GetNestedType("DoCarpoolPickupAndDropoff", kCprAll);
        static readonly Dictionary<Sim, int> sCprSent = new Dictionary<Sim, int>();  // sent home in his own parked car: the day, so that a cancelled order is not given again

        static void ApplyCarpoolRides()
        {
            if (ShortcutOn("ridehomeveh"))
            {
                Patch(typeof(School), "PickUpYoungsters", new Type[] { typeof(Lot), typeof(Lot), typeof(bool), typeof(CASAgeGenderFlags) }, typeof(CprSchoolHook), "PickHook", "PickOrig");
                Patch(typeof(Occupation), "GetWorkersForTakeHome", new Type[] { typeof(Lot), typeof(Lot), typeof(bool) }, typeof(CprWorkHook), "WorkHook", "WorkOrig");
            }
            if (ShortcutOn("teenjobcarpool") && CprHave("teenjobcarpool", sCprPickUp, "GetInCarpool.mbIsPickUp"))
            {
                Patch(typeof(CarpoolManager.GetInCarpool), "Run", Type.EmptyTypes, typeof(CprTeenHook), "RunHook", "RunOrig");
                Patch(typeof(CarpoolManager.GetInCarpool), "Cleanup", Type.EmptyTypes, typeof(CprTeenHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("schoolbusskip") && CprHave("schoolbusskip", sCprRideType, "DoCarpoolPickupAndDropoff"))
            {
                Patch(typeof(RidingPosture), "SimIsRidingHorseAndCanGallop", new Type[] { typeof(Sim) }, typeof(CprHorseHook), "HorseHook", "HorseOrig");
                Patch(sCprRideType, "CheckIfSimShouldSkipCarpool", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot) }, typeof(CprSkipHook), "SkipHook", "SkipOrig");
            }
        }

        // ---- ridehomeveh -------------------------------------------------------------------------------------------------

        // Pure (also used by the check). 0 = as EA has it, 1 = back on the bus, 2 = home with a vehicle of his own.
        // carries: EA found something in the inventory and left him out; usable: he can drive that; other: he can drive another
        // vehicle he carries or the one he is out with, which is parked here.
        internal static int CprRide(bool carries, bool usable, bool other) { return carries ? (usable ? 0 : other ? 2 : 1) : other ? 2 : 0; }

        static IOwnableVehicle CprFirst(Sim s) { return s.Inventory.Find<IOwnableVehicle>(delegate(IGameObject v, object data) { return !(v is BoatOwnable); }); }

        static IOwnableVehicle CprOther(Sim s, Lot start, bool carries)
        {
            if (carries)
                foreach (IOwnableVehicle v in s.Inventory.FindAll<IOwnableVehicle, Vehicle>(true)) if (!(v is Boat) && !(v is CarUFO) && s.CanUseVehicleRightNow(v, true, false)) return v;
            Vehicle r = s.GetReservedVehicle();
            IOwnableVehicle o = r as IOwnableVehicle;
            return o != null && !(r is Boat) && !r.InInventory && r.InWorld && r.LotCurrent == start && r.Parent != null && s.CanUseVehicleRightNow(o, true, false) ? o : null;
        }

        static bool CprBoarding(Sim s) { return s.CurrentInteraction is CarpoolManager.GetInCarpool || s.Posture is SittingInVehicle; }

        // Corrects EA's list for one Sim; back tells whether he belongs on the bus after all.
        static void CprFix(Sim s, Lot start, List<Sim> list, out bool back)
        {
            back = false;
            if (s.Inventory == null || CprBoarding(s)) return;
            IOwnableVehicle first = CprFirst(s);
            bool carries = first != null, usable = carries && first is Vehicle && s.CanUseVehicleRightNow(first, true, false);
            if (!carries && (s.GetReservedVehicle() == null || !list.Contains(s) || s.LotCurrent != start)) return;
            if (usable) return;
            IOwnableVehicle other = CprOther(s, start, carries);
            int way = CprRide(carries, usable, other != null);
            if (way == 0 || !CprTry("ridehomeveh", kCprHome)) return;
            if (way == 1) { back = true; return; }
            list.Remove(s);
            int day;
            bool sent = sCprSent.TryGetValue(s, out day) && day == SimClock.ElapsedCalendarDays(), second = sent && MvmOtherPlace(s, start);  // another place today: secondride (MoveMail.cs)
            if (sent && !(second && ShortcutOn("secondride"))) { if (second) PatchCounters()[kMvmRide]++; return; }
            if (s.InteractionQueue.HasInteractionOfType(CarOwnable.GoHome.Singleton) || s.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.Core.GoHome.Singleton)) return;
            if (sCprSent.Count > 32) sCprSent.Clear();
            sCprSent[s] = SimClock.ElapsedCalendarDays();
            MvmRideFrom(s, start, sent);
            bool there = s.InteractionQueue.AddAfterCheckingForDuplicates(CarOwnable.GoHome.Singleton.CreateInstance(other, s, s.InheritedPriority(), false, true));
            CprDone(there, kCprHome);
            if (second) CprDone(there, kMvmRide);
        }

        public class CprSchoolHook
        {
            public List<Sim> PickHook(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age)
            {
                List<Sim> list = PickOrig(startLot, destLot, bCheckCurrentLot, age);
                try
                {
                    if (list == null || Sim.ActiveActor == null || Sim.ActiveActor.Household == null) return list;
                    List<Sim> sims = Sim.ActiveActor.Household.Sims;  // by index: no enumerator of ours in a frame that can be saved asleep
                    for (int n = 0; n < sims.Count; n++)
                    {
                        Sim s = sims[n];
                        School school = s.School;
                        // EA's own conditions
                        if (s.SimDescription.Age != age || (s.LotCurrent != startLot && bCheckCurrentLot) || (school != null && school.SimToVisit != null)) continue;
                        if (school != null && school.SimToBringOver != null && list.Contains(s)) continue;  // his friend rides with him
                        bool back;
                        CprFix(s, startLot, list, out back);
                        if (!back || list.Contains(s)) continue;
                        if (school != null)
                        {
                            if (AfterschoolActivity.HasAfterschoolActivityOnDays(s, SimClock.CurrentDayOfWeek)) continue;
                            school.FriendsAfterSchool();
                            if (school.SimToVisit != null) continue;
                        }
                        list.Add(s);
                        if (school != null && school.SimToBringOver != null) list.Add(school.SimToBringOver);
                        CprDone(list.Contains(s), kCprHome);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprHome + 2]++; }
                return list;
            }
            public List<Sim> PickOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age) { return null; }
        }

        delegate bool CprAskFn();
        static bool CprAllowed(Occupation o)
        {
            MethodInfo m = null;  // protected virtual: the body of the job's own class
            for (Type t = o.GetType(); m == null && t != null; t = t.BaseType) m = t.GetMethod("AllowToTakeHome", kCprAll | BindingFlags.DeclaredOnly);
            return m != null && ((CprAskFn)Bind(typeof(CprAskFn), o, m))();
        }

        public class CprWorkHook
        {
            public List<Sim> WorkHook(Lot startLot, Lot destLot, bool bCheckCurrentLot)
            {
                List<Sim> list = WorkOrig(startLot, destLot, bCheckCurrentLot);
                try
                {
                    Occupation job = (Occupation)(object)this;
                    if (list == null || Sim.ActiveActor == null || Sim.ActiveActor.Household == null) return list;
                    List<Sim> sims = Sim.ActiveActor.Household.Sims;  // by index, as in PickHook
                    for (int n = 0; n < sims.Count; n++)
                    {
                        Sim s = sims[n];
                        Occupation o = s.Occupation;
                        // EA's own conditions
                        if (o == null || !CprAllowed(o) || o.TakeHomeCarpool != job.TakeHomeCarpool || (s.LotCurrent != startLot && bCheckCurrentLot) || s.OpportunityManager == null
                            || s.OpportunityManager.GetActiveOpportunity(OpportunityCategory.Career) is IStayLateOpportunity) continue;
                        bool back;
                        CprFix(s, startLot, list, out back);
                        if (!back || list.Contains(s)) continue;
                        list.Add(s);
                        CprDone(list.Contains(s), kCprHome);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprHome + 2]++; }
                return list;
            }
            public List<Sim> WorkOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot) { return null; }
        }

        // ---- teenjobcarpool ----------------------------------------------------------------------------------------------

        // Is this the ride to a job of a Sim who also goes to school? EA asks only whether he has a school.
        static bool CprJobRide(CarpoolManager.GetInCarpool i)
        {
            return (bool)sCprPickUp.GetValue(i) && !(i.Target is CarBusSchool) && i.Actor != null && i.Actor.School != null && i.Actor.Occupation != null && !PromSituation.IsHeadedToProm(i.Actor);
        }

        public class CprTeenHook
        {
            public bool RunHook()
            {
                CarpoolManager.GetInCarpool i = null;
                try
                {
                    i = (CarpoolManager.GetInCarpool)(object)this;
                    if (CprJobRide(i) && CprTry("teenjobcarpool", kCprTeen))
                    {
                        // EA's own lines for a Sim without a school; then EA's method runs without its outfit part
                        Sim a = i.Actor;
                        a.Occupation.EnsureSimHasOccupationOutfit();
                        if (a.Posture == a.Standing) a.SwitchToOutfitWithSpin(Sim.ClothesChangeReason.GoingToWork);
                        else
                        {
                            OutfitCategories c;
                            a.GetOutfitForClothingChange(Sim.ClothesChangeReason.GoingToWork, out c);
                            a.OutfitCategoryToUseForRoutingOffLot = c;
                        }
                        sCprPickUp.SetValue(i, false);
                        CprDone(true, kCprTeen);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprTeen + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }

            public void CleanupHook()
            {
                try
                {
                    CarpoolManager.GetInCarpool i = (CarpoolManager.GetInCarpool)(object)this;
                    if (CprJobRide(i) && i.Actor.BuffManager.HasElement(BuffNames.Germy) && i.Actor.HasExitReason(ExitReason.UserCanceled) && !i.Actor.School.IsDayOff && CprTry("teenjobcarpool", kCprTeen))
                    {
                        sCprPickUp.SetValue(i, false);  // the ride to the job was cancelled, not the one to school
                        CprDone(true, kCprTeen);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprTeen + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- schoolbusskip -----------------------------------------------------------------------------------------------

        // Is the running task the driver of a school bus? Only his ride asks for riders who should skip it.
        static bool CprBusAsks()
        {
            Sim d = GameObject.GetObject<Sim>(Simulator.CurrentTask);
            return d != null && d.Posture != null && d.Posture.Container is CarBusSchool;
        }

        // EA then reads Occupation of the student for the way to his work: null without a job (the ride ends in an error for
        // everybody), and with a part-time job he is sent there in place of school.
        static bool CprKeep(Sim s, bool skip) { return !(skip && s != null && s.School != null && CprBusAsks() && CprTry("schoolbusskip", kCprSkip)); }

        public class CprHorseHook
        {
            public static bool HorseHook(Sim sim)
            {
                bool skip = HorseOrig(sim);
                try { if (!CprKeep(sim, skip)) { skip = false; CprDone(true, kCprSkip); } }  // he gets off the horse at the bus (GetInCarpool.GetDismountLocation)
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprSkip + 2]++; }
                return skip;
            }
            public static bool HorseOrig(Sim sim) { return false; }
        }

        public class CprSkipHook
        {
            public bool SkipHook(Sim sim, Lot startLot, Lot destLot)
            {
                bool skip = SkipOrig(sim, startLot, destLot);
                try { if (!CprKeep(sim, skip)) { skip = false; CprDone(true, kCprSkip); } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprSkip + 2]++; }
                return skip;
            }
            public bool SkipOrig(Sim sim, Lot startLot, Lot destLot) { return false; }
        }
    }
}
