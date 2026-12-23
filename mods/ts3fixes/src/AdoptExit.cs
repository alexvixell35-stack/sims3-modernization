using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.UI;

namespace Ts3Fixes
{
    // adoptexit (tuning kAdoptExit, default off; docs/2093). EA bugs [verified, decompiled]: a situation step calls Exit() in an
    // early-out branch but has no return, so the rest of the step runs on the exited situation.
    //   SocialWorkerAdoptionSituation+RouteToLot.OnRoute: on arrival with a fire on the lot the worker says so, is sent to drive
    //     away (OnRouteAway -> WaitToRoute, she comes back later) and the step exits, then goes on: with an adult on the lot it
    //     starts InstantiateNewKid (the adoption picker during the fire), else it shows "no adult on the lot" and sends her away
    //     a second time. The pet adoption situation's same branch has the return.
    //   ImprovedProtestSituation+ProtestOutcomeBrokenUpByPolice.Init: with no organizer Sim it exits, then calls
    //     sim.ShowTNSIfSelectable on the null Sim (NullReferenceException, script error).
    //     The same step returns without any exit when no police Sim is free: the protest then stays until EA's
    //     daily clean-up at 4:00 (ScheduleTodaysprotest ends every protest whose time was up; not in a vacation world).
    // Fix: when the branch's condition holds, EA's branch runs as EA wrote it, then the step returns. Every other case is EA's.
    //   Protest: the step ends as EA ends it when the police do not arrive (OnCopFailedToArrive: FinishedProtestCleanup,
    //   OutcomeFinished, Exit), so no jig, sign or pulse alarm stays on the lot; the same when no police Sim is free.
    //   A widely used gameplay core mod (simler90's) handles both cases in its own body: the protest half acts on EA's body only
    //   (BodyOwner.cs, docs/11900).
    // Every Sim (EA bug fix: the step EA already ended is not run).
    // Counters [9981] adoption fire visits stopped, [9982] would stop (switch off), [9983] protest police steps stopped, [9984] errors.
    public static partial class Fixes
    {
        static BodyOf sAxProtestBody = BodyOf.Other;

        static void ApplyAdoptExit()
        {
            Patch(typeof(SocialWorkerAdoptionSituation.RouteToLot), "OnRoute", new Type[] { typeof(Sim), typeof(float) }, typeof(AxAdoptHook), "OnRouteHook", "OnRouteOrig");
            sAxProtestBody = BodyOwner(typeof(ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice), "Init", new Type[] { typeof(ImprovedProtestSituation) });
            Patch(typeof(ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice), "Init", new Type[] { typeof(ImprovedProtestSituation) }, typeof(AxProtestHook), "InitHook", "InitOrig");
        }

        // EA's fire branch of RouteToLot.OnRoute, then return. true: handled here.
        static bool AxAdoptFire(SocialWorkerAdoptionSituation.RouteToLot step, Sim actor)
        {
            try
            {
                SocialWorkerAdoptionSituation parent = step != null ? step.Parent : null;
                bool fire = parent != null && parent.Lot != null && parent.Lot.IsFireOnLot();
                int v = AdoptExitCore.Decide(ShortcutOn("adoptexit"), fire && actor != null);
                if (v == AdoptExitCore.kWould) { PatchCounters()[9982]++; return false; }
                if (v != AdoptExitCore.kStop) return false;
                MethodInfo away = typeof(SocialWorkerAdoptionSituation.RouteToLot).GetMethod("OnRouteAway", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                Callback onAway = away != null ? Bind(typeof(Callback), step, away) as Callback : null;
                if (onAway == null) { PatchCounters()[9984]++; return false; }
                StyledNotification.Format format = new StyledNotification.Format(Localization.LocalizeString("Gameplay/Services/SocialWorkerAdoptionSituation/RouteToLot:FireOnLot"), actor.ObjectId, StyledNotification.NotificationStyle.kSimTalking);
                StyledNotification.Show(format);
                step.ForceSituationSpecificInteraction(step.Lot, actor, new DriveAwayInServiceCar.Definition(parent.SocialWorkerCar), null, onAway, onAway);
                step.Exit();
                PatchCounters()[9981]++;
                return true;
            }
            catch (Exception) { PatchCounters()[9984]++; return false; }
        }

        // Ends the police step when `dead` (it can go no further), as EA's OnCopFailedToArrive ends it. true: ended here.
        static bool AxProtestEnd(ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice step, ImprovedProtestSituation parent, bool dead)
        {
            try
            {
                int v = AdoptExitCore.Decide(ShortcutOn("adoptexit"), step != null && parent != null && dead);
                if (v == AdoptExitCore.kWould) { PatchCounters()[9982]++; return false; }
                if (v != AdoptExitCore.kStop) return false;
                parent.FinishedProtestCleanup();  // first: the two calls below exit and dispose the protest
                step.OutcomeFinished();
                if (!step.SituationExited) step.Exit();
                PatchCounters()[9983]++;
                return true;
            }
            catch (Exception) { PatchCounters()[9984]++; return false; }
        }

        // Agent check (repro adoptexit-check): hooks in place, switch and counters. The live cases need a fire on the lot when
        // the adoption worker arrives, or a protest whose organizer is gone when the police come (docs/2093 §3).
        public static string AdoptExitCheck(string what)
        {
            int[] c = PatchCounters();
            return "adoptexit " + what + ": hooks=" + (EpSwapCount(typeof(AxAdoptHook)) + EpSwapCount(typeof(AxProtestHook))) + "/2 switch=" + (ShortcutOn("adoptexit") ? 1 : 0)
                + " adoptstopped=" + c[9981] + " would=" + c[9982] + " proteststopped=" + c[9983] + " errors=" + c[9984] + " body=" + BodyWord(sAxProtestBody).Replace(" ", "");
        }

        // Swapped onto SocialWorkerAdoptionSituation+RouteToLot.OnRoute: `this` is EA's step.
        public class AxAdoptHook
        {
            public void OnRouteHook(Sim actor, float x) { if (AxAdoptFire((SocialWorkerAdoptionSituation.RouteToLot)(object)this, actor)) return; OnRouteOrig(actor, x); }
            public void OnRouteOrig(Sim actor, float x) { } // receives SocialWorkerAdoptionSituation+RouteToLot.OnRoute
        }

        // Swapped onto ImprovedProtestSituation+ProtestOutcomeBrokenUpByPolice.Init: `this` is EA's step.
        public class AxProtestHook
        {
            public void InitHook(ImprovedProtestSituation parent)
            {
                if (sAxProtestBody != BodyOf.Ea) { InitOrig(parent); return; }
                ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice step = (ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice)(object)this;
                if (AxProtestEnd(step, parent, parent != null && parent.OrganizerAsSim() == null)) return;
                InitOrig(parent);
                AxProtestEnd(step, parent, step.Cops != null && step.Cops.Count == 0);  // no police Sim was free
            }
            public void InitOrig(ImprovedProtestSituation parent) { } // receives ImprovedProtestSituation+ProtestOutcomeBrokenUpByPolice.Init
        }
    }
}
