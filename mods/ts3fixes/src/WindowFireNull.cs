using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // windowfirenull (kWindowFireNull). [verified, ilspycmd Windows.TestCanBeSetOnFire / PlanRouteToExtinguish /
    // SpreadWindowFire, FireFightingJob WindowFires] TestCanBeSetOnFire asks whether a Sim could reach the window to put it
    // out, by planning EA's extinguish route with Sim.ActiveActor as the router, with no null check.
    // PlanRouteToExtinguish reads actor.RoomId and actor.CreateRoute() first, so with no active Sim it always throws.
    // Its callers are SpreadWindowFire (a repeating world alarm on every window with a major fire) and the firefighter
    // career's WindowFires task. With no active Sim (the last household Sim died: Urnstone / social worker
    // PlumbBob.ForceSelectActor(null), docs/746) each spread tick is a script error and no window catches fire.
    // Switch on: with no active Sim the test answers false (no reachable spot can be judged), which is what the throw
    // already meant for the spread, without the error. Any other case runs EA's body unchanged.
    // Object-level, no Sim targeted: no hh variant.
    // Counters [9000] tests answered false with no active Sim; 9001-9004 spare.
    public static partial class Fixes
    {
        const int kWfn = 9000;

        static void ApplyWindowFireNull()
        {
            if (!Instantiator.kWindowFireNull) return;
            bool ok = Patch(typeof(Windows), "TestCanBeSetOnFire", Type.EmptyTypes, typeof(WfnHook), "TestHook", "TestOrig");
            TunedLog("kWindowFireNull", ok, "windowfirenull hook (Windows.TestCanBeSetOnFire)");
        }

        public abstract class WfnHook : Windows
        {
            public bool TestHook()
            {
                if (Sim.ActiveActor == null && ShortcutOn("windowfirenull")) { PatchCounters()[kWfn]++; return false; }
                return TestOrig();
            }
            public bool TestOrig() { return false; }  // receives Windows.TestCanBeSetOnFire
        }
    }
}
