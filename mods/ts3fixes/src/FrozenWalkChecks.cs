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
    // the Sim. startother: the same, and then the Sim does a second walk to its end. ready: is that over (to be polled).
    // look: one look of the fix. force: the verdict. result: the counters. Every start has its own run object, so a task of an older run cannot write into it.
    // CancelAllInteractions leaves ExitReason.UserCanceled on a Sim whose order was running. EA clears it only when the next
    // order begins, and here none follows: every walk then ended as cancelled before it began. So each try clears it, as EA does.
    public static partial class Fixes
    {
        sealed class FrwcRun
        {
            public Sim Who;
            public FrwWalk Walk;
            public readonly List<Sim> Quiet = new List<Sim>();   // autonomy is off
            public bool Other, Stop, Was, Ready;   // Was: asleep in no list, seen after the call
            public string End = "", Fail = "", SecondEnd = "not asked", Tries = "";   // Tries: the walks that were refused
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

        // One walk. A refused one is written down with what the Sim had on him and how EA's action ended.
        static string FrwcWalk(FrwcRun run, Sim s)
        {
            ExitReason had = s.ExitReason;
            s.ClearExitReasons();   // as InteractionQueue.ProcessOneInteraction does before every order
            Route r = FrwcRoute(s);
            if (!r.PlanResult.Succeeded()) { run.Tries += " [no way of 4 to 12 m: " + r.PlanResult.mType + "]"; return "no way"; }
            Vector3 at = s.Position;
            float from = SimClock.ElapsedTime(TimeUnit.Minutes);
            bool ok = s.RoutingComponent.DoRoute(r);
            if (!ok)
            {
                FrwWalk w;
                run.Tries += " [had " + had + ", now " + s.ExitReason + ", plan " + r.PlanResult.mType + ", " + (s.Position - at).Length().ToString("0.0") + " m in " + (SimClock.ElapsedTime(TimeUnit.Minutes) - from).ToString("0.0") + " min, orders " + s.InteractionQueue.Count
                    + (sFrwWalks.TryGetValue(s.ObjectId.Value, out w) ? ", action " + w.Act.GetType().Name + " " + w.Act.RouteKillType + " " + w.Act.FailureExplanations : ", no action") + "]";
            }
            return "DoRoute said " + ok;
        }

        static void FrwcWalkTask(FrwcRun run)
        {
            try
            {
                bool reset = false;
                int n = 0;   // walks asked for
                float from = SimClock.ElapsedTime(TimeUnit.Minutes);
                // A walk may be refused before it starts (somebody in the way, an order that comes in): a few tries, as long as none has slept.
                while (!run.Stop && n < 6 && SimClock.ElapsedTime(TimeUnit.Minutes) - from < 30f)
                {
                    Sim who = null;
                    for (int i = 0; i < run.Quiet.Count && who == null; i++) if (FrwcFree(run.Quiet[(n + i) % run.Quiet.Count])) who = run.Quiet[(n + i) % run.Quiet.Count];   // the next Sim after a refusal
                    if (who == null)
                    {
                        if (n == 0 && !reset && SimClock.ElapsedTime(TimeUnit.Minutes) - from > 5f)
                        {
                            // Somebody who sits and waits after a visit keeps that through a cancel: once, the first one starts anew.
                            reset = true;
                            foreach (Sim s in run.Quiet) if (!s.HasBeenDestroyed && s.LotCurrent == s.LotHome) { s.SetObjectToReset(); break; }
                        }
                        Simulator.Sleep(0u);
                        continue;
                    }
                    n++;
                    run.Who = who;
                    string end = FrwcWalk(run, who);
                    if (run.Walk != null) { run.End = end; return; }
                    for (int i = 0; i < 20; i++) Simulator.Sleep(0u);
                }
                if (run.Stop) return;
                run.Fail = n == 0 ? "no grown Sim became free and stood in 30 sim-minutes:" : "no walk slept in " + n + " tries:" + run.Tries + ";";
                foreach (Sim s in run.Quiet) if (!s.HasBeenDestroyed) run.Fail += " [" + (s.Posture == null ? "no posture" : s.Posture.GetType().Name) + ", orders " + s.InteractionQueue.Count + ", walks " + s.IsRouting + ", at home " + (s.LotCurrent == s.LotHome) + "]";
            }
            catch (ResetException) { run.End = "reset"; throw; }
            catch (Exception e) { run.End = "exception " + e.GetType().Name; }
        }

        static void FrwcBreakTask(FrwcRun run)
        {
            try
            {
                float from = SimClock.ElapsedTime(TimeUnit.Minutes);
                while (!run.Stop && run.End == "" && run.Fail == "" && SimClock.ElapsedTime(TimeUnit.Minutes) - from < 60f)
                {
                    FrwWalk w;
                    if (run.Who != null && sFrwWalks.TryGetValue(run.Who.ObjectId.Value, out w) && run.Who.IsRouting && FrwSleeps(w.Act)) { run.Walk = w; break; }
                    Simulator.Sleep(0u);
                }
                if (run.Walk == null) { if (run.Fail == "") run.Fail = "the walk was never seen asleep, its end: " + (run.End == "" ? "none" : run.End) + ", tries:" + run.Tries; return; }
                run.Who.RoutingComponent.OnReset();   // alone, as ErrorTrap calls it
                run.At = SimClock.ElapsedTime(TimeUnit.Minutes);
                for (int i = 0; i < 10; i++) Simulator.Sleep(0u);   // time for the engine's own "stopped" event
                run.Was = FrwLost(run.Walk) && run.End == "";
                if (!run.Was) { run.Fail = "the walk ended by itself after the call"; return; }
                if (run.Other)
                {
                    run.Tries = "";
                    string end = "the Sim was never free";
                    from = SimClock.ElapsedTime(TimeUnit.Minutes);
                    for (int n = 0; n < 6 && end != "DoRoute said True" && !run.Stop && run.End == "" && SimClock.ElapsedTime(TimeUnit.Minutes) - from < 30f; )
                    {
                        if (!FrwcFree(run.Who)) { Simulator.Sleep(0u); continue; }
                        n++;
                        Vector3 at = run.Who.Position;
                        end = FrwcWalk(run, run.Who);
                        run.SecondEnd = end + " after " + (run.Who.Position - at).Length().ToString("0") + " m";
                        for (int i = 0; i < 20; i++) Simulator.Sleep(0u);
                    }
                    if (run.Stop) { if (run.End == "" && FrwLost(run.Walk)) FrwWake(run.Walk); return; }   // clean left it to us while the second walk ran
                    if (end != "DoRoute said True") { run.Fail = "second walk: " + end + ", first walk's end: " + (run.End == "" ? "none" : run.End) + ", tries:" + run.Tries; return; }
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
                else if (what == "ready" && !run.Ready && run.Fail == "") line += "not yet: " + (run.Who == null ? "no Sim is free" : run.Was ? "the second walk is under way" : "the walk does not sleep") + (run.Tries == "" ? "" : ", tries:" + run.Tries);
                else if (what == "ready" && run.Ready) line += "list emptied, second walk " + run.SecondEnd + "; ready True";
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
                else line += "start, startother, ready, look, force, result or clean";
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
