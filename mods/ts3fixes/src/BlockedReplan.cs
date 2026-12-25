using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // blockedreplan / blockedreplanhh (docs/12401), EA bug fix, ON.
    //
    // [verified, IL of EA's and of simler90's Sims3GameplaySystems.dll: the same] SimRoutingComponent.DoRoute, after a walk: does a
    // Sim stand where I ended (Route.IsPointObstructedBySim)? If that Sim can't be pushed away, the route is planned again with Sims
    // as obstacles. The new plan is walked only when a second IsPointObstructedBySim names nobody, but that call gets the place where
    // the Sim still stands, not the end of the new plan. Nobody has moved, so the answer is the same Sim: the good plan is dropped,
    // the Sim walks 0.6-2.5 m away and the route has failed.
    //
    // Fix: the second question is answered for the end of the new plan, by EA's own test. If a Sim stands there too, EA's answer stays.
    // DoRoute itself is not touched (Sims are saved in the middle of it, docs/242); these two calls are the only ones of the method in
    // EA's code. The hook does nothing when nobody is in the way, which is nearly every walk.
    //
    // Second question = the same route, the same Sim, on exactly the same spot as the question before. Once per route within
    // kDbrMinutes: EA's loop has no other end when a walk stops at once. A Sim with an exit reason (cancelled, by the player or
    // otherwise) keeps EA's answer. Nothing sleeps in here.
    public static partial class Fixes
    {
        const int kDbrWould = 119621, kDbrFixed = 119622, kDbrErrors = 119623, kDbrWouldHh = 119624, kDbrFixedHh = 119625, kDbrErrorsHh = 119626,
            kDbrAsked = 119627, kDbrGoalTaken = 119628, kDbrCancelled = 119629;
        const int kDbrMax = 8;            // our number: Sims in this state at one time
        const float kDbrMinutes = 10f;    // our number: sim minutes a question is remembered

        // The route weakly (a handle is used again once its route is gone). Each entry is checked against the route, the Sim, the spot and the time before use (a loaded save finds none).
        struct DbrAsk { public WeakReference Route; public ulong Sim; public Vector3 At; public long Ticks; public bool Done; }
        static readonly DbrAsk[] sDbr = new DbrAsk[kDbrMax];

        static void ApplyBlockedReplan()
        {
            if (!Patch(typeof(ScriptCore.Route), "IsPointObstructedBySim", new Type[] { typeof(Vector3) }, typeof(DbrRouteHook), "ObstructedHook", "ObstructedOrig"))
                AppliedLog().Add("blockedreplan: not found: Route.IsPointObstructedBySim");
        }

        public class DbrRouteHook : ScriptCore.Route
        {
            public ObjectGuid ObstructedHook(Vector3 point)
            {
                ObjectGuid by = ObstructedOrig(point);
                if (by == ObjectGuid.InvalidObjectGuid) return by;
                Vector3 goal;
                Sim sim = DbrSecond(this, point, out goal);
                return sim == null ? by : DbrAnswer(sim, by, ObstructedOrig(goal));
            }
            public ObjectGuid ObstructedOrig(Vector3 point) { return ObjectGuid.InvalidObjectGuid; }  // receives ScriptCore.Route.IsPointObstructedBySim's original body
        }

        // Pure: is the remembered question still about this route? Age in ticks since it was asked.
        static bool DbrSame(bool sameRoute, long age, long max) { return sameRoute && age >= 0 && age <= max; }

        // The Sim, when this is the question after the new plan and may be answered for the plan's end; else null.
        static Sim DbrSecond(Route r, Vector3 point, out Vector3 goal)
        {
            goal = point;
            Sim sim = null;
            try
            {
                sim = r.Follower == null ? null : r.Follower.Target as Sim;
                if (sim == null || sim.HasBeenDestroyed) return null;
                ulong id = sim.ObjectId.Value;
                long now = SimClock.CurrentTicks, max = SimClock.ConvertToTicks(kDbrMinutes, TimeUnit.Minutes);
                int k = -1, oldest = 0;
                for (int i = 0; i < kDbrMax; i++)
                {
                    if (DbrSame(sDbr[i].Sim == id && sDbr[i].Route != null && ReferenceEquals(sDbr[i].Route.Target, r), now - sDbr[i].Ticks, max)) { k = i; break; }
                    if (sDbr[i].Ticks > now) sDbr[i].Ticks = 0;  // another save's time
                    if (sDbr[i].Ticks < sDbr[oldest].Ticks) oldest = i;
                }
                if (k >= 0 && sDbr[k].Done) return null;
                if (k < 0 || sDbr[k].At != point)
                {
                    if (k < 0) k = oldest;
                    sDbr[k].Route = new WeakReference(r); sDbr[k].Sim = id; sDbr[k].At = point; sDbr[k].Ticks = now; sDbr[k].Done = false;
                    return null;
                }
                sDbr[k].Done = true;
                PatchCounters()[kDbrAsked]++;
                if (sim.HasExitReason()) { PatchCounters()[kDbrCancelled]++; return null; }
                if (!r.PlanResult.Succeeded() || !r.GetDestPoint(out goal) || !BuValid(goal)) return null;
                return sim;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DbrError(sim, e); return null; }
        }

        static ObjectGuid DbrAnswer(Sim sim, ObjectGuid here, ObjectGuid there)
        {
            int[] c = PatchCounters();
            if (there != ObjectGuid.InvalidObjectGuid) { c[kDbrGoalTaken]++; return here; }
            bool hh = IsPlayerSim(sim) || sim == PlumbBob.SelectedActor;
            if (!ShortcutOn(hh ? "blockedreplanhh" : "blockedreplan")) { c[hh ? kDbrWouldHh : kDbrWould]++; return here; }
            c[hh ? kDbrFixedHh : kDbrFixed]++;
            return there;
        }

        static void DbrError(Sim sim, Exception e)
        {
            int slot = sim != null && IsPlayerSim(sim) ? kDbrErrorsHh : kDbrErrors;
            if (PatchCounters()[slot]++ < 3) DiagLine("blockedreplan: error: " + e.GetType().Name + ": " + e.Message);
        }

        // Harness checks: "run" = the pure rule, "result" = the counters. Read-only.
        public static object BlockedReplanCheck(string what) { return DbrCheck("blockedreplan", what, kDbrWould); }
        public static object BlockedReplanHhCheck(string what) { return DbrCheck("blockedreplanhh", what, kDbrWouldHh); }

        static object DbrCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            string on = ShortcutOn(sw) ? "on" : "off";
            if (what == "result")
            {
                string line = sw + " result (switch " + on + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2]
                    + "; both: asked " + c[kDbrAsked] + ", new goal taken too " + c[kDbrGoalTaken] + ", cancelled " + c[kDbrCancelled];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = DbrSame(true, 0, 10) && DbrSame(true, 10, 10) && !DbrSame(true, 11, 10) && !DbrSame(true, -1, 10) && !DbrSame(false, 0, 10);
            return sw + " check (switch " + on + "): rows " + rows + ", verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
