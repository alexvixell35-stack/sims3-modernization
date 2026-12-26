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
            public int Failed = 1, Looks;  // Failed: real tries that failed; an order that went before it ran is none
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
        // busy: a van order is still there, somebody is dying, or the player gave one of these Sims something to do.
        internal static int UenStep(bool busy, int failed, int looks)
        {
            return looks >= kUenLooks || failed > 2 ? 3 : busy ? 0 : failed;
        }

        // A mark on a Sim who is not on his way home: he is home, or studies in a term that runs.
        internal static bool UenStale(bool university, bool studies) { return !university || studies; }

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

        // The departure this order belongs to, as a number: the hook waits with it, and a save cannot write our own class. After a load
        // there is none and the order counts as one of EA's. False: left by another way, or not now: the next look decides.
        static bool UenBegin(TravelUtil.SitInMovingVanToTriggerTravelHome o, out long hold, out bool ways)
        {
            UenTrip t = null;
            foreach (UenTrip x in sUenTrips) if (x.Order == o) t = x;
            hold = 0;
            ways = t == null || t.Failed < 2;
            if (t != null && (UenGone(o.InstanceActor) || UenDying())) return false;
            hold = SaveHold.Put(t);
            return true;
        }

        static void UenEnd(TravelUtil.SitInMovingVanToTriggerTravelHome o, long hold, bool ok)
        {
            UenTrip t = SaveHold.Get<UenTrip>(hold);
            SaveHold.Drop(hold);
            if (ok) UenLeft(t); else UenFailed(o, t);
        }

        public class UenVanHook
        {
            public bool RunHook()
            {
                TravelUtil.SitInMovingVanToTriggerTravelHome o = (TravelUtil.SitInMovingVanToTriggerTravelHome)(object)this;
                long hold;
                bool ways;
                if (!UenBegin(o, out hold, out ways)) return false;
                bool ok = false;
                try
                {
                    if (ways) ok = RunOrig();
                    else { UenLeave(o); ok = true; }
                }
                finally { UenEnd(o, hold, ok); }  // finally: a reset ends an order too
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

        // Sims who left lose their mark (EA takes it back only at the end of its order) and are no longer ours.
        static void UenPrune(List<Sim> who)
        {
            foreach (Sim s in who) if (s != null && s.SimDescription != null && GameStates.IsEarlyDepartureSim(s.SimDescription.SimDescriptionId)) s.SimDescription.IsDroppingOut = false;
            who.RemoveAll(UenGone);
        }

        static List<Sim> UenWho(TravelUtil.SitInMovingVanToTriggerTravelHome o)
        {
            List<Sim> who = new List<Sim>();
            if (o.InstanceActor != null) who.Add(o.InstanceActor);
            if (o.TravelingSims != null) foreach (Sim s in o.TravelingSims) if (s != null && !who.Contains(s)) who.Add(s);
            return who;
        }

        // The order went through. Also one the player or the end of the term gave while ours was waiting.
        static void UenLeft(UenTrip t)
        {
            try
            {
                if (t != null) { sUenTrips.Remove(t); UenDone(true, kUenVan); }
                foreach (UenTrip x in sUenTrips) UenPrune(x.Who);
            }
            catch (Exception) { PatchCounters()[kUenVan + 2]++; }
        }

        // t: the departure this order of ours belongs to; null: an order of EA's.
        static void UenFailed(TravelUtil.SitInMovingVanToTriggerTravelHome o, UenTrip t)
        {
            try
            {
                if (UenTravels()) { if (t != null) UenLeft(t); return; }  // the trip resets everybody
                if (t != null) { if (!UenGone(o.InstanceActor)) t.Failed++; return; }
                List<Sim> who = UenWho(o);
                UenPrune(who);
                if (who.Count == 0) return;
                // one departure for each Sim: an order for Sims we already look after counts as a try of theirs
                for (int i = sUenTrips.Count - 1; i >= 0; i--)
                {
                    UenTrip x = sUenTrips[i];
                    if (!x.Who.Exists(who.Contains)) continue;
                    foreach (Sim s in x.Who) if (!who.Contains(s)) who.Add(s);
                    sUenTrips.RemoveAt(i);
                    if (t == null || x.Failed > t.Failed) t = x;
                }
                if (t != null) { t.Who = who; t.Failed = Math.Min(2, t.Failed + 1); sUenTrips.Add(t); }
                else if (UenTry("dropoutfail", kUenVan)) UenWatch(who);
            }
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
                UenPrune(t.Who);
                if (t.Who.Count == 0 || UenTravels() || !ShortcutOn("dropoutfail")) { sUenTrips.Remove(t); return; }
                int step = UenStep(UenDying() || t.Who.Exists(UenBusy), t.Failed, t.Looks++);
                if (step == 3) { UenGiveUp(t); return; }
                if (step != 0) UenPush(t);
                UenNext(t);
            }
            catch (Exception) { UenGiveUp(t); }
        }

        // EA waits for a dying Sim at the end of the term too, whoever of the household it is.
        static bool UenDying()
        {
            if (Household.ActiveHousehold != null) foreach (Sim s in Household.ActiveHousehold.AllActors) if (s != null && s.InteractionQueue != null && s.IsDying()) return true;
            return false;
        }

        // The van order pushes everything of a lower priority out of the queue, so it waits for what the player ordered.
        static bool UenBusy(Sim s)
        {
            if (s.InteractionQueue == null) return true;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i is TravelUtil.SitInMovingVanToTriggerTravelHome || (!i.Autonomous && i.GetPriority().Level == InteractionPriorityLevel.UserDirected)) return true;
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
            s.InteractionQueue.AddNext(o);  // refused: the next look does the same step again
        }

        // The end of EA's order without the ways: EA takes the Sims home too when the drive after the meeting point fails.
        static void UenLeave(TravelUtil.SitInMovingVanToTriggerTravelHome o)
        {
            UenEarly early = (UenEarly)Bind(typeof(UenEarly), o, sUenEarly);
            Sims3.Gameplay.Gameflow.Singleton.DisableSave(o, "Ui/Caption/HUD/DisasterSaveError:Traveling");  // as EA's order
            try
            {
                List<Sim> who = UenWho(o);
                bool stays = early(o.InstanceActor);  // true: another student's term runs on, only these Sims leave
                foreach (Sim s in who)
                {
                    if (stays && s != o.InstanceActor && !UenGone(s)) early(s);
                    if (s.SimDescription != null) s.SimDescription.IsDroppingOut = false;
                }
                if (!stays) ((UenHome)Bind(typeof(UenHome), o, sUenHome))();
            }
            finally { Sims3.Gameplay.Gameflow.Singleton.EnableSave(o); }
        }

        static void UenGiveUp(UenTrip t)
        {
            sUenTrips.Remove(t);
            PatchCounters()[kUenVan + 2]++;
            try { UenUnmark(t.Who); }
            catch (Exception) { PatchCounters()[kUenVan + 2]++; }
        }

        // Nothing worked: the Sims stay, so they are shown as staying and can be called and sent home again.
        static void UenUnmark(List<Sim> who)
        {
            HudModel hud = Sims3.UI.Responder.Instance.HudModel as HudModel;
            foreach (Sim s in who)
            {
                if (UenGone(s)) continue;
                s.SimDescription.IsDroppingOut = false;
                if (hud != null) hud.OnSimCurrentWorldChanged(true, s.SimDescription);
            }
        }

        // EA forbids saving while the order runs, so a mark in a save belongs to a departure that failed or still waits in the queue.
        // Nothing of EA's takes back a mark that came home with a Sim: he would be sent away again in his next term.
        static void UenWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                sUenTrips.Clear();
                if (Household.ActiveHousehold == null) return;
                List<Sim> who = new List<Sim>(), stale = new List<Sim>();
                foreach (Sim s in Household.ActiveHousehold.AllActors)
                    if (!UenGone(s) && s.SimDescription.IsDroppingOut) (UenStale(GameUtils.IsUniversityWorld(), s.OccupationAsAcademicCareer != null) ? stale : who).Add(s);
                if (stale.Count > 0 && ShortcutOn("dropoutfail")) UenUnmark(stale);
                if (who.Count > 0 && !UenTravels() && UenTry("dropoutfail", kUenVan)) UenWatch(who);
            }
            catch (Exception) { PatchCounters()[kUenVan + 2]++; }
        }
    }
}
