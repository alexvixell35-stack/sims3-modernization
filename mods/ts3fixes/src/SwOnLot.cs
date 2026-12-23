using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // socialworkeronlot (#87, what and why: EaFixes.cs). With the worker already on the lot, EA's WaitToRoute.Init starts
    // RouteToLot at once, inside the situation's constructor. Here the visit stays in WaitToRoute for one sim-minute; then our
    // alarm (never saved) starts RouteToLot exactly as EA does on the lot, without the checks of EA's off-lot TimeToRoute.
    // For a save made in that minute the visit also holds EA's own alarm (TimeToRoute, always saved, kSwSpare minutes), which
    // EA's CleanUp removes with the state. SocialWorkerWorldLoad knows it by its RepeatLength, which EA leaves 0 and never reads
    // on an alarm that does not repeat, and sets our alarm again. EA's own alarm goes on through TimeToRoute, with
    // EA's checks: an adoption or put-up visit waits while no teen or older is home, or ends with an inactive household.
    public static partial class Fixes
    {
        delegate Situation SwState();

        const float kSwMinute = 1f, kSwSpare = 30f;  // spare: far enough that one slow tick cannot fire both alarms
        static readonly FieldInfo sSwTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static readonly FieldInfo sSwStarted = typeof(ServiceSituation).GetField("mbServiceStarted", kInstAll);
        static Situation sSwHold;  // the visit whose EA WaitToRoute.Init runs now: its RouteToLot must not start yet
        static bool sSwHeld;       // and it did ask to start
        static Situation sSwWait;  // the visit whose new WaitToRoute only gets the alarm

        static void ApplySocialWorkerOnLot()
        {
            Patch(typeof(SocialWorkerChildAbuseSituation.RouteToLot), "Init", typeof(SwAbuseHook), "InitHook", "InitOrig");
            Patch(typeof(SocialWorkerAdoptionSituation.RouteToLot), "Init", typeof(SwAdoptHook), "InitHook", "InitOrig");
            Patch(typeof(SocialWorkerPetAdoptionSituation.RouteToLot), "Init", typeof(SwPetAdoptHook), "InitHook", "InitOrig");
            Patch(typeof(SocialWorkerPetPutUpSituation.RouteToLot), "Init", typeof(SwPutUpHook), "InitHook", "InitOrig");
            Patch(typeof(SocialWorkerChildAbuseSituation.WaitToRoute), "Init", typeof(SwAbuseWaitHook), "InitHook", "InitOrig");
            Patch(typeof(SocialWorkerAdoptionSituation.WaitToRoute), "Init", typeof(SwAdoptWaitHook), "InitHook", "InitOrig");
            Patch(typeof(SocialWorkerPetAdoptionSituation.WaitToRoute), "Init", typeof(SwPetAdoptWaitHook), "InitHook", "InitOrig");
            Patch(typeof(SocialWorkerPetPutUpSituation.WaitToRoute), "Init", typeof(SwPutUpWaitHook), "InitHook", "InitOrig");
        }

        // RouteToLot.Init: true while EA's WaitToRoute.Init of the same visit runs. Every other call runs at once.
        static bool SwHold(Situation parent)
        {
            if (parent == null || sSwHold != parent) return false;
            sSwHeld = true;
            return true;
        }

        // EA's saved alarm of this wait (a list of one AlarmManager.Timer), null when it is gone.
        static IEnumerable SwTimers(Situation wait)
        {
            FieldInfo alarm = wait.GetType().GetField("mAlarmHandle", kInstAll);
            IDictionary all = sSwTimers == null || alarm == null ? null : sSwTimers.GetValue(AlarmManager.Global) as IDictionary;
            object h = all == null ? null : alarm.GetValue(wait);
            return h != null && all.Contains(h) ? all[h] as IEnumerable : null;
        }

        // EA's on-lot step, one minute late. No owner: an alarm that is not saved goes away when its owner is reset.
        static void SwStartSoon(Situation wait, Situation parent, Sim worker, bool lost)
        {
            AlarmManager am = AlarmManager.Global;
            SwRouteStart start = new SwRouteStart();
            start.Wait = wait; start.Visit = parent; start.Worker = worker; start.Lost = lost;
            am.AlarmWillYield(am.AddAlarm(kSwMinute, TimeUnit.Minutes, start.Run, "Ts3Fixes socialworkeronlot", AlarmType.NeverPersisted, null));
        }

        // Named, not a lambda: child abuse can sleep below Run, and a save then names this frame.
        public class SwRouteStart
        {
            public Situation Wait, Visit;
            public Sim Worker;
            public bool Lost;  // Wait is a RouteToLot whose Init never ran (a visit of a v0.3.4 save)
            public void Run()
            {
                if (Lost && !SwNeverRan(Visit)) return;
                if (Visit.Child != Wait || Visit.SituationExited || Worker.HasBeenDestroyed) return;
                if (Lost && Visit is SocialWorkerChildAbuseSituation) Worker.EnableSocialsOnSim(); // its CleanUp counts them down once
                Visit.SetState(SwRoute(Visit));
            }
        }

        static Situation SwRoute(Situation parent)
        {
            SocialWorkerChildAbuseSituation abuse = parent as SocialWorkerChildAbuseSituation;
            if (abuse != null) return new SocialWorkerChildAbuseSituation.RouteToLot(abuse);
            SocialWorkerAdoptionSituation adopt = parent as SocialWorkerAdoptionSituation;
            if (adopt != null) return new SocialWorkerAdoptionSituation.RouteToLot(adopt);
            SocialWorkerPetAdoptionSituation pet = parent as SocialWorkerPetAdoptionSituation;
            if (pet != null) return new SocialWorkerPetAdoptionSituation.RouteToLot(pet);
            return new SocialWorkerPetPutUpSituation.RouteToLot((SocialWorkerPetPutUpSituation)parent);
        }

        // v0.3.4 moved RouteToLot.Init to an alarm on a closure of ours, whose compiler-made name no later build has: after
        // a save made in that minute the visit still has to run its Init. All four Inits of EA first set
        // mbServiceStarted (OnServiceStarting), nothing clears it, and no earlier state sets it: a visit whose Init ran, in
        // whatever place and with whatever queue, is never taken for one of these.
        static bool SwNeverRan(Situation visit)
        {
            SocialWorkerSituation v = visit as SocialWorkerSituation;
            return v != null && v.Child != null && v.Worker != null && v.Child.GetType().Name == "RouteToLot"
                && sSwStarted != null && !(bool)sSwStarted.GetValue(v);
        }

        // World load, whatever the switch says: visits saved in our minute get our alarm again.
        public static void SocialWorkerWorldLoad()
        {
            foreach (Situation s in Situation.sAllSituations)
            {
                SocialWorkerSituation visit = s as SocialWorkerSituation;
                if (visit == null || visit.Child == null || visit.Worker == null) continue;
                if (SwNeverRan(visit)) { SwStartSoon(visit.Child, visit, visit.Worker, true); continue; }
                if (visit.Child.GetType().Name != "WaitToRoute") continue;  // a later state's own minute timer is not ours
                IEnumerable timers = SwTimers(visit.Child);
                if (timers == null) continue;
                foreach (object t in timers)
                    if ((float)t.GetType().GetField("RepeatLength").GetValue(t) == kSwMinute) { SwStartSoon(visit.Child, visit, visit.Worker, false); break; }
            }
        }

        static void SwWaitInit(Situation wait, Situation parent, Sim worker, AlarmTimerCallback init, SwState again)
        {
            FieldInfo alarm = wait.GetType().GetField("mAlarmHandle", kInstAll);
            MethodInfo time = wait.GetType().GetMethod("TimeToRoute", kInstAll);
            AlarmManager am = AlarmManager.Global;
            if (parent != null && sSwWait == parent)
            {
                AlarmHandle h = am.AddAlarm(kSwSpare, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), wait, time), "Ts3Fixes socialworkeronlot", AlarmType.AlwaysPersisted, worker);
                am.AlarmWillYield(h); // the mark is saved with the alarm
                alarm.SetValue(wait, h);
                IEnumerable timers = SwTimers(wait);
                if (timers != null) foreach (object t in timers) t.GetType().GetField("RepeatLength").SetValue(t, kSwMinute);
                SwStartSoon(wait, parent, worker, false);
                return;
            }
            bool on = alarm != null && time != null && worker != null && wait.Lot != null && ShortcutOn("socialworkeronlot");
            if (!on || worker.LotCurrent != wait.Lot)
            {
                init();
                // the worker can be on the lot when EA's longer wait ends
                if (on && parent.Child == wait) am.AlarmWillYield((AlarmHandle)alarm.GetValue(wait));
                return;
            }
            sSwHold = parent;
            sSwHeld = false;
            try { init(); }
            finally { sSwHold = null; }
            if (!sSwHeld || parent.SituationExited) return; // EA's Init ended the visit itself
            // SetState cleans up the RouteToLot that never started; child abuse's CleanUp counts the worker's socials down once
            if (parent is SocialWorkerChildAbuseSituation) worker.EnableSocialsOnSim();
            sSwWait = parent;
            try { parent.SetState(again()); }
            finally { sSwWait = null; }
            PatchCounters()[383]++;
        }

        public class SwAbuseHook
        {
            public void InitHook(SocialWorkerChildAbuseSituation parent) { if (!SwHold(parent)) InitOrig(parent); }
            public void InitOrig(SocialWorkerChildAbuseSituation parent) { } // receives RouteToLot.Init's original header
        }
        public class SwAdoptHook
        {
            public void InitHook(SocialWorkerAdoptionSituation parent) { if (!SwHold(parent)) InitOrig(parent); }
            public void InitOrig(SocialWorkerAdoptionSituation parent) { }
        }
        public class SwPetAdoptHook
        {
            public void InitHook(SocialWorkerPetAdoptionSituation parent) { if (!SwHold(parent)) InitOrig(parent); }
            public void InitOrig(SocialWorkerPetAdoptionSituation parent) { }
        }
        public class SwPutUpHook
        {
            public void InitHook(SocialWorkerPetPutUpSituation parent) { if (!SwHold(parent)) InitOrig(parent); }
            public void InitOrig(SocialWorkerPetPutUpSituation parent) { }
        }

        // `this` is really the WaitToRoute. InitOrig is a compiled call: reflection cannot invoke a swapped Init (Mono's
        // InternalInvoke checks the target against the hook class, RefTable.cs).
        public class SwAbuseWaitHook
        {
            public void InitHook(SocialWorkerChildAbuseSituation parent) { SwWaitInit((object)this as Situation, parent, parent.Worker, delegate { InitOrig(parent); }, delegate { return new SocialWorkerChildAbuseSituation.WaitToRoute(parent); }); }
            public void InitOrig(SocialWorkerChildAbuseSituation parent) { } // receives WaitToRoute.Init's original header
        }
        public class SwAdoptWaitHook
        {
            public void InitHook(SocialWorkerAdoptionSituation parent) { SwWaitInit((object)this as Situation, parent, parent.Worker, delegate { InitOrig(parent); }, delegate { return new SocialWorkerAdoptionSituation.WaitToRoute(parent); }); }
            public void InitOrig(SocialWorkerAdoptionSituation parent) { }
        }
        public class SwPetAdoptWaitHook
        {
            public void InitHook(SocialWorkerPetAdoptionSituation parent) { SwWaitInit((object)this as Situation, parent, parent.Worker, delegate { InitOrig(parent); }, delegate { return new SocialWorkerPetAdoptionSituation.WaitToRoute(parent); }); }
            public void InitOrig(SocialWorkerPetAdoptionSituation parent) { }
        }
        public class SwPutUpWaitHook
        {
            public void InitHook(SocialWorkerPetPutUpSituation parent) { SwWaitInit((object)this as Situation, parent, parent.Worker, delegate { InitOrig(parent); }, delegate { return new SocialWorkerPetPutUpSituation.WaitToRoute(parent); }); }
            public void InitOrig(SocialWorkerPetPutUpSituation parent) { }
        }
    }
}
// tools/selftest/socialworker/run.ts
// mutant: ["route state starts inside the constructor","if (parent == null || sSwHold != parent) return false;","return false;"]
// mutant: ["route state never starts","if (parent == null || sSwHold != parent) return false;",""]
// mutant: ["alarm not saved","AlarmType.AlwaysPersisted, worker)","AlarmType.NeverPersisted, worker)"]
// mutant: ["our alarm cannot yield","am.AlarmWillYield(h);",""]
// mutant: ["alarm outlives the visit","alarm.SetValue(wait, h);",""]
// mutant: ["our own start cannot yield","am.AlarmWillYield(am.AddAlarm(kSwMinute,","((Action<AlarmHandle>)delegate { })(am.AddAlarm(kSwMinute,"]
// mutant: ["our own start is saved","AlarmType.NeverPersisted, null)","AlarmType.AlwaysPersisted, null)"]
// mutant: ["our own start goes with a worker reset","AlarmType.NeverPersisted, null)","AlarmType.NeverPersisted, worker)"]
// mutant: ["starts after the visit moved on","if (Visit.Child != Wait || ","if ("]
// mutant: ["socials of a worker that is gone","if (Visit.Child != Wait || Visit.SituationExited || Worker.HasBeenDestroyed) return;\n                if (Lost && Visit is SocialWorkerChildAbuseSituation) Worker.EnableSocialsOnSim();","if (Lost && Visit is SocialWorkerChildAbuseSituation) Worker.EnableSocialsOnSim();\n                if (Visit.Child != Wait || Visit.SituationExited || Worker.HasBeenDestroyed) return;"]
// mutant: ["starts with a deleted worker"," || Worker.HasBeenDestroyed) return;",") return;"]
// mutant: ["no start of our own","SwStartSoon(wait, parent, worker, false);",""]
// mutant: ["spare alarm not marked","SetValue(t, kSwMinute);","SetValue(t, 0f);"]
// mutant: ["EA's own wait taken for ours","GetValue(t) == kSwMinute)","GetValue(t) >= 0f)"]
// mutant: ["nothing at world load","if (timers == null) continue;","continue;"]
// mutant: ["spare alarm as early as ours","kSwSpare = 30f;","kSwSpare = 1f;"]
// mutant: ["EA's alarm cannot yield","if (on && parent.Child == wait) am.AlarmWillYield(","if (false) am.AlarmWillYield("]
// mutant: ["switch ignored","&& ShortcutOn(\"socialworkeronlot\")",""]
// mutant: ["off the lot waits one minute","if (!on || worker.LotCurrent != wait.Lot)","if (!on)"]
// mutant: ["refused visit waits","if (!sSwHeld || parent.SituationExited) return;",""]
// mutant: ["worker's socials stay off","if (parent is SocialWorkerChildAbuseSituation) worker.EnableSocialsOnSim();",""]
// mutant: ["hold never ends","finally { sSwHold = null; }","finally { }"]
// mutant: ["wait flag never ends","finally { sSwWait = null; }","finally { }"]
// mutant: ["a lost start not repaired","if (SwNeverRan(visit)) {","if (false) {"]
// mutant: ["a started visit started again","&& !(bool)sSwStarted.GetValue(v);",";"]
// mutant: ["any state counts as a lost start","&& v.Child.GetType().Name == \"RouteToLot\"",""]
// mutant: ["a start that ran after all runs again","if (Lost && !SwNeverRan(Visit)) return;",""]
// mutant: ["socials of a lost start","if (Lost && Visit is SocialWorkerChildAbuseSituation) Worker.EnableSocialsOnSim();",""]
// mutant: ["a later state's minute timer taken for ours","if (visit.Child.GetType().Name != \"WaitToRoute\") continue;",""]
// mutant: ["no new wait state","try { parent.SetState(again()); }","try { }"]
// mutant: ["not counted","PatchCounters()[383]++;",""]
