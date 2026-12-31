using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of CrowdOnTime.cs (docs/12644). Real: EA's crowd, its update task, its stage events, EA's OnAudienceRouteFail and notices.
    // Forced: the moment, the missing task of a loaded show, the gig (made without its constructor: no alarm, never scheduled).
    public static partial class Fixes
    {
        delegate void GnoFailFn(Sim actor, float x);
        static CrowdMonsterBase sCotCrowd;  // the test crowd, between the steps

        static void CotUndo()
        {
            CrowdMonsterBase crowd = sCotCrowd;
            sCotCrowd = null;
            if (crowd != null && !crowd.HasBeenDestroyed) crowd.Destroy();
        }

        static int CotMembers(CrowdMonsterBase crowd, bool waiting)  // all, or those with a reaction still waiting
        {
            FieldInfo queued = typeof(CrowdMonsterSACSSlave).GetField("mQueuedState", kInstAll);
            int n = 0;
            foreach (CrowdMonsterSACSSlave s in (CrowdMonsterSACSSlave[])sCotSacs.GetValue(crowd))
                if (s != null && (!waiting || (CrowdMonster.CrowdMonsterState)queued.GetValue(s) != CrowdMonster.CrowdMonsterState.None)) n++;
            return n;
        }

        static ObjectGuid CotId(CrowdMonsterBase crowd) { return (ObjectGuid)sCotTask.GetValue(crowd); }

        // make: a crowd in front of the home, the first event. cue: is the first reaction done (healthy, both arms)? Then start and cheer. force: read.
        static string CotStep(string what, Sim me)
        {
            if (what == "make")
            {
                CotUndo();
                if (!GameUtils.IsInstalled(ProductVersion.EP6)) return "needs Showtime; verdict: SETUP";
                sCotCrowd = GlobalFunctions.CreateObject("CrowdMonsterStandingPlaceJig", ProductVersion.EP6, me.LotHome.GetCenterPosition(), 0, Vector3.UnitZ, null, null) as CrowdMonsterBase;
                if (sCotCrowd == null) return "no crowd; verdict: SETUP";
                sCotCrowd.CueNextPerformanceState(ShowEventType.kShowSetup);
                return "members: " + CotMembers(sCotCrowd, false);
            }
            CrowdMonsterBase crowd = sCotCrowd;
            if (crowd == null || crowd.HasBeenDestroyed) return "no crowd; verdict: SETUP";
            if (what == "cue")
            {
                int first = CotMembers(crowd, true);
                ObjectGuid task = CotId(crowd);
                crowd.CueNextPerformanceState(ShowEventType.kShowStart);
                crowd.CueNextPerformanceState(ShowEventType.kShowPerformanceHigh);
                return "first reaction waiting: " + first + ", same task: " + (task.IsValid && task == CotId(crowd));
            }
            try
            {
                int all = CotMembers(crowd, false), late = CotMembers(crowd, true);
                Simulator.DestroyObject(CotId(crowd));  // a loaded show: the task is gone, its id is empty
                sCotTask.SetValue(crowd, ObjectGuid.InvalidObjectGuid);
                crowd.CueNextPerformanceState(ShowEventType.kShowPerformanceNormal);
                ObjectGuid again = CotId(crowd);
                crowd.CueNextPerformanceState(ShowEventType.kShowPerformanceLow);
                bool one = again == CotId(crowd);
                crowd.DestroyAllSlaves();  // the end of the show
                crowd.CueNextPerformanceState(ShowEventType.kShowEnd);
                bool stopped = !CotId(crowd).IsValid;
                return "members " + all + ", still waiting " + late + ", task again after a load: " + again.IsValid + ", only one: " + one + ", stopped at the end: " + stopped
                    + "; verdict: " + (all == 0 || !one || !stopped ? "WRONG" : late == 0 && again.IsValid ? "FIXED" : late * 2 > all && !again.IsValid ? "BROKEN" : "WRONG");
            }
            finally { CotUndo(); }
        }

        static int GnoShown(string text)  // notices with this text in the game's list
        {
            NotificationManager m = NotificationManager.Instance;
            Dictionary<NotificationManager.TNSCategory, List<Notification>> all = m == null ? null
                : (Dictionary<NotificationManager.TNSCategory, List<Notification>>)typeof(NotificationManager).GetField("mNotifications", kInstAll).GetValue(m);
            if (all == null) return -1;
            int n = 0;
            foreach (List<Notification> list in all.Values)
                foreach (Notification x in list) if (BtnShown(x as StyledNotification) == text) n++;
            return n;
        }

        static string GnoForce(Sim me)
        {
            Sim guest = null;
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.IsHuman && !s.IsSelectable && s.Household != null && !ReferenceEquals(s.LotCurrent, me.LotHome) && !s.IsGreetedOnLot(me.LotHome)) { guest = s; break; }
            if (guest == null) return "no townie elsewhere; verdict: SETUP";
            SingerCareer job = (SingerCareer)FormatterServices.GetUninitializedObject(typeof(SingerCareer));
            job.OwnerDescription = me.SimDescription;
            JobCreationSpec spec = (JobCreationSpec)FormatterServices.GetUninitializedObject(typeof(JobCreationSpec));
            spec.mOccupation = job;
            spec.mLot = me.LotHome;
            Gig gig = (Gig)FormatterServices.GetUninitializedObject(typeof(Gig));
            sGnoSpec.SetValue(gig, spec);
            typeof(Gig).GetField("mDesiredAudienceSize", kInstAll).SetValue(gig, 8);
            GnoFailFn fail = (GnoFailFn)Bind(typeof(GnoFailFn), gig, typeof(Gig).GetMethod("OnAudienceRouteFail", kInstAll));
            string text = Localization.LocalizeString(me.IsFemale, "Gameplay/PerformanceCareers:AudienceFailure");
            int start = GnoShown(text);
            if (start < 0) return "no notice list; verdict: SETUP";
            for (int i = 0; i < 4; i++) fail(guest, 0f);
            int half = GnoShown(text) - start;  // healthy: 4 of 8 is not more than half
            fail(guest, 0f);
            int passed = GnoShown(text) - start;  // healthy: the fifth shows it
            for (int i = 0; i < 2; i++) fail(guest, 0f);
            guest.GreetSimOnLot(me.LotHome);
            fail(guest, 0f);
            int end = GnoShown(text) - start, counted = (int)sGnoFails.GetValue(gig);
            bool greeted = guest.IsGreetedOnLot(me.LotHome);
            return "notices after 4 of 8: " + half + ", after 5: " + passed + ", after 8: " + end + ", counted: " + counted + ", guest still greeted: " + greeted
                + "; verdict: " + (half != 0 || passed != 1 || counted != 8 || greeted ? "WRONG" : end == 1 ? "FIXED" : end == 4 ? "BROKEN" : "WRONG");
        }

        static object CotRun(string sw, string what, int slot, string clearAt)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (live != "") line += "hook missing: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else
                {
                    if (what == clearAt) for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += slot == kCotWould ? CotStep(what, me) : GnoForce(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        public static object CrowdOnTimeCheck(string what) { return CotRun("crowdontime", what, kCotWould, "make"); }
        public static object GigNoticeOnceCheck(string what) { return CotRun("gignoticeonce", what, kGnoWould, "force"); }
    }
}
