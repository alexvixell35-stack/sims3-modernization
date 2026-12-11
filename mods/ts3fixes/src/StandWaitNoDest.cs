using System;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // standwaitnodest / standwaitnodesthh (docs/955 §2, default off). A Sim whose route has no destination left stands in
    // the obstacle stand-and-wait to its timeout.
    //
    // [verified, decompiled] ObstacleEncounteredRouteInterruptAction.StandAndWaitCycleHandler replans a failed route each
    // cycle and answers "keep waiting" when the replan fails, whatever the failure was (StandWait.cs, docs/686). A replan
    // that fails with FailedBecauseNoDestinationSpecified when standwaitfix plans it without people too has no goal to
    // wait for. [verified, logs] lead queue (docs/901): routes with 3 or more such replans 1,621 in ~1,200 logs (up to 34
    // on one route), UseDishwasher on one lot 102, UseToilet 171, MopPuddle 75, GrabAServing 41, WashDishes 86; standwaitlog
    // waits that ran 20-22 sim-minutes with 1-4 failed people-free passes: MopPuddle (4 passes, nobody near), GoHome (3),
    // GetInPool (2). The interaction fails at the timeout anyway; the Sim stood for nothing.
    //
    // Fix, in standwaitfix's blocked cycle (StandWait.cs SwfCycle), the sibling of standwaitsocial (docs/686 §30): after
    // kStandWaitSocialPasses people-free passes in a row that found no destination, the wait ends the way the timeout ends
    // it (the handler answers "not elected to exit", the route fails the game's way). Social halves keep standwaitsocial's
    // rule; a pass that fails for any other reason (no path, a lock, an object) keeps the game's wait; a Sim at the route's
    // end keeps it too (standwaitfix makes no pass then). Nothing is teleported, no route is changed. Needs standwaitfix
    // (default on): the passes are its plans.
    // Scope: standwaitnodest for NPCs, standwaitnodesthh for household and selected Sims (standwaitfixhh makes their passes).
    // Default: standwaitnodest on since the v0.3.4 RC (Instantiator.kStandWaitNoDest), standwaitnodesthh off.
    // Off = compare mode (would). Counters 6220-6224. Check: StandWaitNoDestCheck. No swap (StandWait.cs's cycle hook).
    public static partial class Fixes
    {
        const int kSwndWaits = 6220, kSwndGaveUp = 6221, kSwndWould = 6222, kSwndExempt = 6223, kSwndErrors = 6224;

        // A people-free pass of this wait failed. noDest: its result was "no destination specified". true = end the wait now.
        static bool SwndPassFailed(SwfState st, Sim sim, bool noDest, bool yieldDue, int[] c)
        {
            try
            {
                st.NoDestRun = StandWaitNoDestCore.Run(st.NoDestRun, SwsSocial(sim), noDest);
                if (st.NoDestRun == 0) return false;
                if (st.NoDestRun == 1 && st.NoDestPasses == 0) c[kSwndWaits]++;
                st.NoDestPasses++;
                bool fixOn = ShortcutOn("standwaitnodest");
                bool inScope = fixOn && SwfInScope(sim, ShortcutOn("standwaitnodesthh"));
                switch (StandWaitNoDestCore.Decide(st.NoDestRun, Instantiator.kStandWaitSocialPasses, fixOn, inScope, yieldDue))
                {
                    case StandWaitSocialCore.kWould:
                        if (st.NoDestWould == 0) { st.NoDestWould = st.Blocked; c[kSwndWould]++; }
                        break;
                    case StandWaitSocialCore.kExempt:
                        if (!st.NoDestExempt) { st.NoDestExempt = true; c[kSwndExempt]++; }
                        break;
                    case StandWaitSocialCore.kGiveUp:
                        st.NoDestGaveUp = st.Blocked;
                        c[kSwndGaveUp]++;
                        return true;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSwndErrors]++; }
            return false;
        }

        static string SwndEnd(SwfState st)
        {
            if (st.NoDestPasses == 0) return "";
            return ", no destination: " + st.NoDestPasses + " failed people-free passes, " + (st.NoDestGaveUp > 0 ? "gave up cycle " + st.NoDestGaveUp
                : st.NoDestExempt ? "exempt (household)" : st.NoDestWould > 0 ? "would give up cycle " + st.NoDestWould : "kept (under " + StandWaitSocialCore.Passes(Instantiator.kStandWaitSocialPasses) + " in a row)");
        }

        // StandWaitNoDestCheck result: the counters and the last wait's line. run: the rules.
        public static object StandWaitNoDestCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "standwaitnodest: waits with a people-free pass that found no destination " + c[kSwndWaits] + "; on: gave up " + c[kSwndGaveUp] + ", exempt " + c[kSwndExempt]
                + "; off: would give up " + c[kSwndWould] + "; errors " + c[kSwndErrors] + "; give up after " + StandWaitSocialCore.Passes(Instantiator.kStandWaitSocialPasses) + " such passes in a row";
            if (what == "result") return counters + (sSwfLast.Length > 0 ? "; last standwait: " + sSwfLast : "");
            if (what != "run") return "standwaitnodest <run|result>";
            int two = StandWaitNoDestCore.Run(StandWaitNoDestCore.Run(0, false, true), false, true);
            bool ok = StandWaitNoDestCore.Decide(two, 2, true, true, false) == StandWaitSocialCore.kGiveUp
                && StandWaitNoDestCore.Run(1, false, false) == 0 && StandWaitNoDestCore.Run(3, true, true) == 0
                && StandWaitNoDestCore.Decide(1, 2, true, true, false) == StandWaitSocialCore.kKeep;
            return "standwaitnodest: rules " + (ok ? "ok" : "FAILED") + ", switch " + (ShortcutOn("standwaitnodest") ? "on" : "off") + (ShortcutOn("standwaitnodesthh") ? " (+hh)" : "")
                + ", standwaitfix " + (ShortcutOn("standwaitfix") ? "on" : "off (no passes, nothing to count)") + "; " + counters;
        }
    }
}
