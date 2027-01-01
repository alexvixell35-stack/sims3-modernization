using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // The check of docs/12713. clean: wakes the walk of an older run if it still sleeps, and gives the family back; a few
    // seconds later start: the grown Sims of the family at home drop their orders, the first one who is free walks (EA's
    // DoRoute, in a task of the check), and as soon as the walk sleeps RoutingComponent.OnReset is called without a reset of
    // the Sim. startother: the same, and then the Sim does a second walk to its end. look: one look of the fix. force: the
    // verdict. result: the counters. Every start has its own run object, so a task of an older run cannot write into it.
    public static partial class Fixes
    {
        sealed class FrwcRun
        {
            public Sim Who;
            public FrwWalk Walk;
            public readonly List<Sim> Quiet = new List<Sim>();   // autonomy is off
            public bool Other, Stop, Was, Ready;   // Was: asleep in no list, seen after the call
            public string End = "", Fail = "", SecondEnd = "not asked";
            public float At;
        }

        static FrwcRun sFrwcRun;

        static bool FrwcFree(Sim s)
        {
            return !s.HasBeenDestroyed && s.LotCurrent == s.LotHome && s.Parent == null && s.Posture is Sim.StandingPosture && s.InteractionQueue.Count == 0 && !s.IsRouting;
        }

        static Route FrwcRoute(Sim s)
        {
            Route r = s.CreateRoute();
            r.ExecutionFromNonSimTaskIsSafe = true;
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = s.Position; d.mfMinRadius = 4f; d.mfMaxRadius = 12f; d.mfPreferredRadius = 7f;
            r.AddDestination(d);
            r.Plan();
            return r;
        }

        static void FrwcWalkTask(FrwcRun run)
        {
            try
            {
                bool reset = false;
                float from = SimClock.ElapsedTime(TimeUnit.Minutes);
                while (!run.Stop && run.Who == null && SimClock.ElapsedTime(TimeUnit.Minutes) - from < 20f)
                {
                    foreach (Sim s in run.Quiet) if (FrwcFree(s)) { run.Who = s; break; }
                    if (run.Who == null && !reset && SimClock.ElapsedTime(TimeUnit.Minutes) - from > 5f)
                    {
                        // Somebody who sits and waits after a visit keeps that through a cancel: once, the first one starts anew.
                        reset = true;
                        foreach (Sim s in run.Quiet) if (!s.HasBeenDestroyed && s.LotCurrent == s.LotHome) { s.SetObjectToReset(); break; }
                    }
                    if (run.Who == null) Simulator.Sleep(0u);
                }
                if (run.Stop) return;
                if (run.Who == null)
                {
                    run.Fail = "no grown Sim became free and stood in 20 sim-minutes:";
                    foreach (Sim s in run.Quiet) if (!s.HasBeenDestroyed) run.Fail += " [" + (s.Posture == null ? "no posture" : s.Posture.GetType().Name) + ", orders " + s.InteractionQueue.Count + ", walks " + s.IsRouting + ", at home " + (s.LotCurrent == s.LotHome) + "]";
                    return;
                }
                // A walk may be refused before it starts (somebody in the way, an order that comes in): a few tries, as long as none has slept.
                for (int n = 0; n < 6 && !run.Stop; n++)
                {
                    Route r = FrwcRoute(run.Who);
                    if (!r.PlanResult.Succeeded()) { run.Fail = "no walk of 4 to 12 m from where the Sim stands"; return; }
                    string end = "DoRoute said " + run.Who.RoutingComponent.DoRoute(r);
                    if (run.Walk != null || n == 5) { run.End = end; return; }
                    for (int i = 0; i < 20; i++) Simulator.Sleep(0u);
                }
            }
            catch (ResetException) { run.End = "reset"; throw; }
            catch (Exception e) { run.End = "exception " + e.GetType().Name; }
        }

        static void FrwcBreakTask(FrwcRun run)
        {
            try
            {
                float from = SimClock.ElapsedTime(TimeUnit.Minutes);
                while (!run.Stop && run.End == "" && run.Fail == "" && SimClock.ElapsedTime(TimeUnit.Minutes) - from < 40f)
                {
                    FrwWalk w;
                    if (run.Who != null && sFrwWalks.TryGetValue(run.Who.ObjectId.Value, out w) && run.Who.IsRouting && FrwSleeps(w.Act)) { run.Walk = w; break; }
                    Simulator.Sleep(0u);
                }
                if (run.Walk == null) { if (run.Fail == "") run.Fail = "the walk never slept, its end: " + (run.End == "" ? "none" : run.End); return; }
                run.Who.RoutingComponent.OnReset();   // alone, as ErrorTrap calls it
                run.At = SimClock.ElapsedTime(TimeUnit.Minutes);
                for (int i = 0; i < 10; i++) Simulator.Sleep(0u);   // time for the engine's own "stopped" event
                run.Was = FrwLost(run.Walk) && run.End == "";
                if (!run.Was) { run.Fail = "the walk ended by itself after the call"; return; }
                if (run.Other)
                {
                    Route r = FrwcRoute(run.Who);
                    if (!r.PlanResult.Succeeded()) { run.Fail = "no second walk of 4 to 12 m"; return; }
                    Vector3 at = run.Who.Position;
                    run.SecondEnd = "DoRoute said " + run.Who.RoutingComponent.DoRoute(r) + " after " + (run.Who.Position - at).Length().ToString("0") + " m";
                    if (!run.SecondEnd.StartsWith("DoRoute said True")) { run.Fail = "second walk: " + run.SecondEnd; return; }
                    if (run.End != "") { run.Fail = "the first walk ended during the second"; return; }
                }
                run.Ready = true;
            }
            catch (ResetException) { run.Fail = "reset"; throw; }
            catch (Exception e) { run.Fail = "exception " + e.GetType().Name; }
        }

        public static object FrozenWalkCheck(string what)
        {
            string line = "frozenwalk " + what + " (switch " + (ShortcutOn("frozenwalk") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                FrwcRun run = sFrwcRun;
                if (what == "result") line += "would " + kFrw + "=" + c[kFrw] + ", done " + (kFrw + 1) + "=" + c[kFrw + 1] + ", errors " + (kFrw + 2) + "=" + c[kFrw + 2] + ", put back " + (kFrw + 3) + "=" + c[kFrw + 3];
                else if (what == "start" || what == "startother") line += FrwcStart(c, what == "startother");
                else if (what == "clean") line += FrwcClean();
                else if (run == null) line += "ready False: no start step before; verdict: SETUP";
                else if (!run.Ready) line += "ready False: " + (run.Fail != "" ? run.Fail : run.Who == null ? "no Sim is free yet" : run.Was ? "the second walk is under way" : "the walk does not sleep yet " + run.End) + "; verdict: SETUP";
                else if (what == "look")
                {
                    bool lost = FrwLost(run.Walk), routing = run.Who.IsRouting;
                    FrwPass();
                    line += "before this look: walk sleeps and is in no list " + lost + ", counts as walking " + routing + "; second walk " + run.SecondEnd + "; ready True";
                }
                else if (what == "force")
                {
                    bool sleeps = FrwSleeps(run.Walk.Act), routing = run.Who.IsRouting;
                    float min = SimClock.ElapsedTime(TimeUnit.Minutes) - run.At;
                    line += "list emptied " + min.ToString("0") + " min ago, was asleep in no list " + run.Was + ", second walk " + run.SecondEnd + ", still asleep " + sleeps + ", the walk's end: " + (run.End == "" ? "none" : run.End);
                    if (sleeps && run.End == "") line += "; verdict: BROKEN";
                    else if (!sleeps && run.End == "DoRoute said False" && !routing) line += "; verdict: FIXED";
                    else line += ", counts as walking " + routing + "; verdict: UNCLEAR";
                }
                else line += "start, startother, look, force, result or clean";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string FrwcStart(int[] c, bool other)
        {
            if (sFrwcRun != null) return "ready False: clean first, and wait a few seconds; verdict: SETUP";
            for (int i = 0; i < 4; i++) c[kFrw + i] = 0;
            if (sFrwList == null || sFrwSleeper == null) return "ready False: a field of the game was not found; verdict: SETUP";
            Sim me = Sim.ActiveActor;
            if (me == null || me.Household == null) return "ready False: no selected Sim; verdict: SETUP";
            FrwcRun run = new FrwcRun();
            run.Other = other;
            foreach (Sim s in new List<Sim>(me.Household.Sims))
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.LotCurrent != s.LotHome) continue;
                s.Autonomy.IncrementAutonomyDisabled();
                run.Quiet.Add(s);
                s.InteractionQueue.CancelAllInteractions();
            }
            if (run.Quiet.Count == 0) return "ready False: no grown human of the family at home; verdict: SETUP";
            sFrwcRun = run;
            Simulator.AddObject(new LoopTask(delegate { FrwcWalkTask(run); }));
            Simulator.AddObject(new LoopTask(delegate { FrwcBreakTask(run); }));
            return "grown Sims at home " + run.Quiet.Count + "; ready True";
        }

        static string FrwcClean()
        {
            FrwcRun run = sFrwcRun;
            sFrwcRun = null;
            if (run == null) return "cleaned";
            string done = "";
            run.Stop = true;
            if (run.Walk != null && run.End == "" && FrwSleeps(run.Walk.Act) && !FrwOtherWalk(run.Walk))
            {
                FrwWake(run.Walk);
                done = "walk woken, ";
            }
            foreach (Sim s in run.Quiet) if (!s.HasBeenDestroyed && s.Autonomy != null) s.Autonomy.DecrementAutonomyDisabled();
            return done + "cleaned";
        }
    }
}
