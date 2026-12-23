using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The end of a university term (docs/12307). Three switches, all ON by default. No tuning value changes. [verified, decompiled]
    // Counters are would / fixed / errors. The hooks always go in, the switches are read per call.
    //
    //   examcheatfreeze  [116603-116605] a Sim caught cheating in the last exam keeps his grade, as after any other last exam
    //   termdonefee      [116606-116608] leaving university after the term was counted costs no scholarship
    //   dropoutfail      [116609-116611] a failed way to the moving van is tried again from where the Sim stands, then he is taken home
    public static partial class Fixes
    {
        const int kUenFreeze = 116603, kUenFee = 116606, kUenVan = 116609;
        const BindingFlags kUenAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kUenMinutes = 10f;  // our number: one look in 10 Sim minutes
        const int kUenLooks = 72;       // our number: the last look is 12 Sim hours after the failure

        static readonly FieldInfo sUenSchedule = typeof(AcademicCareer).GetField("mCourseSchedule", kUenAll), sUenSpec = typeof(Job).GetField("Specification", kUenAll);
        static readonly Type sUenOrder = typeof(TravelUtil.SitInMovingVanToTriggerTravelHome);
        static readonly MethodInfo sUenEarly = sUenOrder.GetMethod("HandleEarlySingleDeparture", kUenAll), sUenHome = sUenOrder.GetMethod("TriggerTravelToHomeWorld", kUenAll);
        delegate bool UenEarly(Sim sim);
        delegate void UenHome();

        // A departure that failed. Only for this visit: cleared at every world load.
        class UenTrip
        {
            public List<Sim> Who;
            public int Tries, Looks;
            public TravelUtil.SitInMovingVanToTriggerTravelHome Order;
        }
        static readonly List<UenTrip> sUenTrips = new List<UenTrip>();

        static bool UenTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }
        static void UenDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static void ApplyUniEnd()
        {
            if (sUenSchedule == null || sUenSpec == null) AppliedLog().Add("examcheatfreeze: not found: AcademicCareer.mCourseSchedule or Job.Specification");
            else Patch(typeof(AcademicCareer), "RemoveJob", new Type[] { typeof(Job), typeof(bool) }, typeof(UenJobHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(AcademicDegreeManager), "DropOut", new Type[] { typeof(Sim) }, typeof(UenDropHook), "DropHook", "DropOrig");
            if (sUenEarly == null || sUenHome == null) { AppliedLog().Add("dropoutfail: not found: TravelUtil.SitInMovingVanToTriggerTravelHome"); return; }
            Patch(typeof(TravelUtil.SitInMovingVanToTriggerTravelHome), "Run", Type.EmptyTypes, typeof(UenVanHook), "RunHook", "RunOrig");
            World.OnWorldLoadFinishedEventHandler -= UenWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += UenWorldLoaded;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the grade stand still when this course ends? begun: its hour has come; others: courses still ahead today without it.
        internal static bool UenFreezes(bool testDay, bool test, bool begun, int others) { return testDay && test && begun && others == 0; }

        internal static bool UenFree(bool hasManager, bool termRuns, bool aid) { return hasManager && !termRuns && aid; }

        // One look at a failed departure: 0 wait, 1 the order again from where the Sim stands, 2 home without the way to the van, 3 give up and take the marks back.
        internal static int UenStep(bool queued, bool dying, int tries, int looks)
        {
            return looks >= kUenLooks ? 3 : queued || dying ? 0 : tries == 0 ? 1 : tries == 1 ? 2 : 3;
        }

        // ---- examcheatfreeze ---------------------------------------------------------------------------------------------

        public class UenJobHook
        {
            public bool RemoveHook(Job job, bool bCleanup)
            {
                bool r = RemoveOrig(job, bCleanup);
                try { UenFreeze((AcademicCareer)(object)this, job as AcademicCourse); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUenFreeze + 2]++; }
                return r;
            }
            public bool RemoveOrig(Job job, bool bCleanup) { return false; }
        }

        // EA asks "is there another course today" while the exam that just ended early still counts as the next one.
        static void UenFreeze(AcademicCareer c, AcademicCourse gone)
        {
            Sim s = c.OwnerSim;
            if (gone == null || s == null || s.Motives == null || SimClock.CurrentDayOfWeek != AcademicCourse.TestDay || !gone.IsTest()) return;
            Motive m = s.Motives.GetMotive(CommodityKind.AcademicPerformance);
            List<AcademicCareer.CourseCreationSpec> all = (List<AcademicCareer.CourseCreationSpec>)sUenSchedule.GetValue(c);
            if (m == null || !m.HasDecay || all == null) return;
            object spec = sUenSpec.GetValue(gone);
            int others = 0;
            bool begun = false;
            float now = SimClock.HoursPassedOfDay;
            foreach (AcademicCareer.CourseCreationSpec x in all)
            {
                if ((SimClock.CurrentDayOfWeek & x.mJobCreationSpec.JobStaticData.DaysAvailable) == 0) continue;
                if (ReferenceEquals(x.mJobCreationSpec, spec)) begun = now >= x.mCourseStartTime;
                else if (now < x.mCourseStartTime + (float)x.mJobCreationSpec.JobStaticData.HoursAvailable) others++;
            }
            if (!UenFreezes(true, true, begun, others) || !UenTry("examcheatfreeze", kUenFreeze)) return;
            m.FreezeDecay(false);
            UenDone(!m.HasDecay, kUenFreeze);
        }

        // ---- termdonefee -------------------------------------------------------------------------------------------------

        public class UenDropHook
        {
            public static void DropHook(Sim sim)
            {
                try
                {
                    AcademicDegreeManager m = sim == null ? null : sim.DegreeManager;
                    if (UenFree(m != null, m != null && sim.OccupationAsAcademicCareer != null, m != null && m.GetFinacialAidType() != FinancialAidtype.None) && UenTry("termdonefee", kUenFee))
                    {
                        m.IsDroppingOut = true;  // the rest of EA's method: the mark of a Sim on his way home
                        UenDone(true, kUenFee);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUenFee + 2]++; }
                DropOrig(sim);
            }
            public static void DropOrig(Sim sim) { }
        }

        // ---- dropoutfail -------------------------------------------------------------------------------------------------

        public class UenVanHook
        {
            public bool RunHook()
            {
                TravelUtil.SitInMovingVanToTriggerTravelHome o = (TravelUtil.SitInMovingVanToTriggerTravelHome)(object)this;
                UenTrip t = null;
                foreach (UenTrip x in sUenTrips) if (x.Order == o) t = x;
                if (t != null && t.Tries > 1) { UenLeave(o); sUenTrips.Remove(t); return true; }
                bool ok;
                try { ok = RunOrig(); }
                catch (ResetException) { UenFailed(o, t); throw; }
                if (!ok) UenFailed(o, t);
                else if (t != null) sUenTrips.Remove(t);
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // Not here any more, or already on the way home.
        static bool UenGone(Sim s)
        {
            return s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Household == null || s.Household != Household.ActiveHousehold || GameStates.IsEarlyDepartureSim(s.SimDescription.SimDescriptionId);
        }
        static bool UenTravels() { return GameStates.IsTravelling || GameStates.TravellingHome || !GameUtils.IsUniversityWorld(); }

        static void UenFailed(TravelUtil.SitInMovingVanToTriggerTravelHome o, UenTrip t)
        {
            try
            {
                if (UenTravels() || t != null) return;  // on the way home, or an order of ours: its next look decides
                List<Sim> who = new List<Sim>();
                if (!UenGone(o.InstanceActor)) who.Add(o.InstanceActor);
                if (o.TravelingSims != null) foreach (Sim s in o.TravelingSims) if (!UenGone(s) && !who.Contains(s)) who.Add(s);
                if (who.Count > 0 && UenTry("dropoutfail", kUenVan)) UenWatch(who);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUenVan + 2]++; }
        }

        static void UenWatch(List<Sim> who)
        {
            UenTrip t = new UenTrip();
            t.Who = who;
            sUenTrips.Add(t);
            UenNext(t);
        }

        static void UenNext(UenTrip t) { AlarmManager.Global.AddAlarm(kUenMinutes, TimeUnit.Minutes, delegate { UenLook(t); }, "ts3fixes dropoutfail", AlarmType.NeverPersisted, Household.ActiveHousehold); }

        static void UenLook(UenTrip t)
        {
            try
            {
                if (!sUenTrips.Contains(t)) return;
                t.Who.RemoveAll(UenGone);
                if (t.Who.Count == 0 || UenTravels() || !ShortcutOn("dropoutfail")) { sUenTrips.Remove(t); return; }
                bool dying = false;
                foreach (Sim s in t.Who) dying |= s.IsDying();  // EA waits for a dying Sim at the end of the term too
                int step = UenStep(UenQueued(t.Order), dying, t.Tries, t.Looks++);
                if (step == 3) { sUenTrips.Remove(t); UenUnmark(t.Who); PatchCounters()[kUenVan + 2]++; return; }
                if (step != 0) { t.Tries++; UenPush(t); }
                UenNext(t);
            }
            catch (Exception) { sUenTrips.Remove(t); PatchCounters()[kUenVan + 2]++; }
        }

        static bool UenQueued(InteractionInstance i)
        {
            Sim s = i == null ? null : i.InstanceActor;
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            foreach (InteractionInstance x in s.InteractionQueue.InteractionList) if (x == i) return true;
            return false;
        }

        // EA's order as TravelUtil.TriggerTravelHomeFromUniversity makes it, but the meeting point is where the Sim stands.
        static void UenPush(UenTrip t)
        {
            Sim s = t.Who.Contains(PlumbBob.SelectedActor) ? PlumbBob.SelectedActor : t.Who[0];
            Lot lot = LotManager.GetFarthestLot(s.LotCurrent) ?? LotManager.GetWorldLot();
            TravelUtil.SitInMovingVanToTriggerTravelHome o = TravelUtil.SitInMovingVanToTriggerTravelHome.Singleton.CreateInstance(lot, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false) as TravelUtil.SitInMovingVanToTriggerTravelHome;
            List<Sim> others = new List<Sim>();
            List<ulong> ids = new List<ulong>();
            foreach (Sim x in t.Who) { ids.Add(x.SimDescription.SimDescriptionId); if (x != s) others.Add(x); }
            o.TravelingSims = others;
            o.TravelingSimsGuids = ids;
            o.GatherLocation = s.Position;
            t.Order = o;
            UenDone(s.InteractionQueue.AddNext(o), kUenVan);
        }

        // The end of EA's order without the ways: EA takes the Sims home too when the drive after the meeting point fails.
        static void UenLeave(TravelUtil.SitInMovingVanToTriggerTravelHome o)
        {
            UenEarly early = (UenEarly)Bind(typeof(UenEarly), o, sUenEarly);
            List<Sim> who = new List<Sim>();
            who.Add(o.InstanceActor);
            if (o.TravelingSims != null) who.AddRange(o.TravelingSims);
            bool stays = early(o.InstanceActor);  // true: another student's term runs on, only these Sims leave
            foreach (Sim s in who)
            {
                if (stays && s != o.InstanceActor && !UenGone(s)) early(s);
                if (s.SimDescription != null) s.SimDescription.IsDroppingOut = false;
            }
            if (!stays) ((UenHome)Bind(typeof(UenHome), o, sUenHome))();
        }

        // Nothing worked: the Sims stay, so they are shown as staying and can be called and sent home again.
        static void UenUnmark(List<Sim> who)
        {
            HudModel hud = Sims3.UI.Responder.Instance.HudModel as HudModel;
            foreach (Sim s in who)
            {
                s.SimDescription.IsDroppingOut = false;
                if (hud != null) hud.OnSimCurrentWorldChanged(true, s.SimDescription);
            }
        }

        // EA forbids saving during the order, so a mark in a save belongs to a departure that failed.
        static void UenWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                sUenTrips.Clear();
                if (UenTravels() || Household.ActiveHousehold == null) return;
                List<Sim> who = new List<Sim>();
                foreach (Sim s in Household.ActiveHousehold.AllActors) if (!UenGone(s) && s.SimDescription.IsDroppingOut) who.Add(s);
                if (who.Count > 0 && UenTry("dropoutfail", kUenVan)) UenWatch(who);
            }
            catch (Exception) { PatchCounters()[kUenVan + 2]++; }
        }
    }
}
