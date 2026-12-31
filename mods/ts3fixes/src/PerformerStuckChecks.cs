using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of PerformerStuck.cs (docs/12631). Real: the hired performer (the game's own request and assignment), the show with its timer,
    // SetObjectToReset, and the function of the end-of-show timer. Forced: he starts at once at the front of the home (no trip, no walk to the show's place),
    // the reset comes while the order for the first act is queued, and the timer's function is called early.
    public static partial class Fixes
    {
        static PerformerSituation sPstShow; static Service sPstLast; static DateAndTime sPstReset;

        static string PstMake(Sim me)
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null) return "no home";
            sPstShow = null;
            Service[] all = new Service[] { Magician.Instance, Singer.Instance, PerformanceArtist.Instance };
            foreach (Service s in all)
            {
                if (s == null || s == sPstLast || s.IsAnySimAssignedToLot(home)) continue;
                s.MakeServiceRequest(home, true, me.ObjectId, true);
                ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), s, typeof(Service).GetMethod("CheckForAssignment", kInstAll)))();
                foreach (PerformerSituation p in Situation.GetSituations<PerformerSituation>())
                    if (p.Service == s && p.Lot == home && !p.SituationExited) sPstShow = p;
                if (sPstShow == null) continue;
                sPstLast = s;
                return "hired a performer: True (" + s.GetType().Name + ", costs " + sPstShow.CostTotal() + ")";
            }
            return "hired a performer: False";
        }

        static string PstResetShow()
        {
            PerformerSituation p = sPstShow;
            if (p == null || p.SituationExited || p.Worker == null || p.Worker.HasBeenDestroyed) return "no performer";
            p.Worker.SetPosition(p.Lot.EntryPoint());
            PerformerSituation.ShowSituation show = new PerformerSituation.ShowSituation(p);
            p.SetState(show);
            // the walk to the show's place is taken as done: its order goes, and its own "Arrived" starts the show
            foreach (InteractionInstance i in new List<InteractionInstance>(p.Worker.InteractionQueue.InteractionList))
                if (i is PerformerSituation.StartShow) { i.InteractionObjectPair.ClearCallbacks(); p.Worker.InteractionQueue.RemoveInteractionByRef(i); }
            typeof(PerformerSituation.ShowSituation).GetMethod("Arrived", kInstAll).Invoke(show, new object[] { p.Worker, 0f });
            string leaf = p.GetLeaf().GetType().Name;
            int orders = PstOrders(p);
            sPstReset = SimClock.CurrentTime();
            p.Worker.SetObjectToReset();
            return "reset during the show: " + (p.GetLeaf() != show && orders > 0) + " (" + leaf + ", orders " + orders + ")";
        }

        static string PstForce()
        {
            PerformerSituation p = sPstShow;
            if (p == null || p.SituationExited || p.Worker == null || p.Worker.HasBeenDestroyed) return "the performer is gone; verdict: SETUP";
            float since = SimClock.ElapsedTime(TimeUnit.Minutes, sPstReset);
            bool timer = SraLive((AlarmHandle)typeof(PerformerSituation).GetField("FinishedAlarm", kInstAll).GetValue(p));
            int orders = PstOrders(p); bool pause = PstPause(p);
            DiagLine("performerstuck numbers: " + p.GetLeaf().GetType().Name + ", " + (int)since + " sim-minutes since the reset, orders " + orders + ", pause running " + pause
                + ", end timer running " + timer + ", next state set " + (p.NextState != null) + ", acts " + p.TrickCount);
            // stuck = longer than the pause of 5 sim-minutes without an order, and the show has not ended by itself
            string set = !(p.Child is PerformerSituation.ShowSituation) ? "the show ended by itself" : p.NextState != null || !timer ? "the end timer has run already"
                : orders > 0 || pause ? "the show goes on after the reset" : since < 6f ? "too early" : null;
            string r;
            if (set != null) r = set + "; verdict: SETUP";
            else
            {
                AlarmTimerCallback end = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), p, typeof(PerformerSituation).GetMethod("TimeToGo", kInstAll));
                end();  // bind-ok
                bool leaving = p.Child is ServiceSituation.HangAroundBeforeLeaving<PerformerSituation> || p.Child is ServiceSituation.LeaveLot<PerformerSituation>;
                bool still = p.Child is PerformerSituation.ShowSituation;
                r = "stuck after the reset, end of the show called, leaving: " + leaving + ", still in the show: " + still + "; verdict: " + (leaving ? "FIXED" : still ? "BROKEN" : "WRONG");
            }
            sPstShow = null;
            p.Exit();  // he goes home, unpaid
            return r;
        }

        public static object PerformerStuckCheck(string what)
        {
            string line = "performerstuck " + what + " (switch " + (ShortcutOn("performerstuck") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kPstWould + "=" + (c[kPstWould] > 0 ? 1 : 0) + ", done " + (kPstWould + 1) + "=" + (c[kPstWould + 1] > 0 ? 1 : 0) + ", errors " + (kPstWould + 2) + "=" + c[kPstWould + 2];
                else if (me == null) line += "no selected Sim";
                else if (what == "make")
                {
                    for (int i = 0; i < 3; i++) c[kPstWould + i] = 0;
                    line += PstMake(me);
                }
                else line += what == "reset" ? PstResetShow() : PstForce();
            }
            catch (Exception ex) { line += "failed: " + (ex.InnerException ?? ex).GetType().Name + " " + (ex.InnerException ?? ex).Message; }
            DiagLine(line);
            return line;
        }
    }
}
