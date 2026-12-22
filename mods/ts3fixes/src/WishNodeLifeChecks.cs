using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Forced repros of docs/2903 (wishpromisedretest, wishkillremove, wishcompletefirst). Each op builds the bad state on
    // nodes of its own (ActiveDreamNode.CreateNodeForPotentialStartTesting: no listener, not in the Sim's real manager) and
    // calls EA's own method once; the line reports the counter deltas of that one call and what EA's method answered.
    //   WishNodeLifeCheck("retest")   promised wish of the selected Sim about an NPC, in slot 1 of a test manager (EA's
    //                                 private ctor: no listeners, not the active manager); the NPC's Contactable flag is
    //                                 cleared for the call (restored after) and EA's RetestNode runs.
    //                                 Off: the node is on EA's timeout list (BROKEN). On: not retested, not on it (FIXED).
    //   WishNodeLifeCheck("kill")     a wish node with SatisfyTime 0 gets EA's KillNode, then EA's Update(1 min).
    //                                 Off: NoNews, the node stays (BROKEN). On: TimedOut (FIXED). Control: unkilled node NoNews.
    //   WishNodeLifeCheck("complete") a wish node with SatisfyTime > 0, its time past SatisfyTime and complete
    //                                 (SetDebugComplete), then EA's Update(0). Off: TimedOut (BROKEN). On: Completed (FIXED).
    //                                 Control: the same node not complete stays TimedOut.
    //   WishNodeLifeCheck("run")      pure decision rows of WnlAwayRule / WnlUpdateRule.
    //   WishNodeLifeCheck("result")   one line "wishnodelife result (retest on|off, kill on|off, first on|off): ..." (also to ts3native.log).
    public static partial class Fixes
    {
        delegate void WnlRetestFn(ActiveDreamNode node, int i, List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList);
        static string WnlCounters()
        {
            int[] c = PatchCounters();
            return "kept 30460=" + c[kWnlKept] + ", kept would 30461=" + c[kWnlKeptWould] + ", retest errors 30462=" + c[kWnlRetestErr]
                + ", killed removed 30463=" + c[kWnlKill] + ", kill would 30464=" + c[kWnlKillWould] + ", completed first 30465=" + c[kWnlFirst]
                + ", first would 30466=" + c[kWnlFirstWould] + ", update errors 30467=" + c[kWnlUpdErr];
        }

        static string WnlOn(string s) { return ShortcutOn(s) ? "on" : "off"; }

        // Visits non-root wish node instances of all loaded trees (bounded), first match wins.
        static DreamNodeInstance WnlFindInstance(Predicate<DreamNodeInstance> want)
        {
            System.Reflection.FieldInfo f = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kW86All);
            IDictionary all = f == null ? null : f.GetValue(null) as IDictionary;
            if (all == null) return null;
            int seen = 0;
            foreach (object v in all.Values)
            {
                DreamTree t = v as DreamTree;
                if (t == null || t.Nodes == null) continue;
                foreach (DreamNodeInstanceBase b in t.Nodes)
                {
                    DreamNodeInstance d = b as DreamNodeInstance;
                    if (d == null || d.Primitive == null || d.IsRootNode) continue;
                    if (++seen > 20000) return null;
                    if (want(d)) return d;
                }
            }
            return null;
        }

        public static object WishNodeLifeCheck(string what)
        {
            if (what == "result")
            {
                string line = "wishnodelife result (retest " + WnlOn("wishpromisedretest") + ", kill " + WnlOn("wishkillremove") + ", first "
                    + WnlOn("wishcompletefirst") + "): " + WnlCounters();
                DiagLine(line);
                return line;
            }
            if (what == "run") return WnlRows();
            if (what != "retest" && what != "kill" && what != "complete") return "wishnodelife <retest|kill|complete|run|result>";
            Sim sim = W86CheckSim();
            if (sim == null) return "wishnodelife force " + what + ": no selected Sim with a wish manager; verdict: NOBUG";
            int[] c = PatchCounters();
            int[] b = (int[])c.Clone();
            string detail;
            bool broken = false, fixd = false;
            try
            {
                if (what == "retest") detail = WnlForceRetest(sim, out broken, out fixd);
                else if (what == "kill") detail = WnlForceKill(sim, out broken, out fixd);
                else detail = WnlForceComplete(sim, out broken, out fixd);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { detail = "threw " + e.GetType().Name; }
            int err = (c[kWnlRetestErr] - b[kWnlRetestErr]) + (c[kWnlUpdErr] - b[kWnlUpdErr]);
            string sw = what == "retest" ? "wishpromisedretest" : what == "kill" ? "wishkillremove" : "wishcompletefirst";
            int fx = what == "retest" ? kWnlKept : what == "kill" ? kWnlKill : kWnlFirst;
            int wd = what == "retest" ? kWnlKeptWould : what == "kill" ? kWnlKillWould : kWnlFirstWould;
            int dFix = c[fx] - b[fx], dWould = c[wd] - b[wd];
            string verdict = err > 0 ? "NOBUG" : broken && dWould > 0 && dFix == 0 ? "BROKEN" : fixd && dFix > 0 && dWould == 0 ? "FIXED" : "NOBUG";
            return "wishnodelife force " + what + " (switch " + WnlOn(sw) + "): " + detail + "; would " + dWould + ", fixed " + dFix + ", errors " + err + "; verdict: " + verdict;
        }

        static string WnlForceRetest(Sim sim, out bool broken, out bool fixd)
        {
            broken = fixd = false;
            if (sWnlRetest == null || sDcActive == null || sW86MPromise == null || sW86MActor == null) return "EA fields not found";
            SimDescription npc = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s == null || s.HasBeenDestroyed ? null : s.SimDescription;
                if (d == null || s == sim || !d.IsHuman || !d.TeenOrAbove || d.IsDead || !d.Contactable || d.IsServicePerson) continue;
                npc = d; break;
            }
            if (npc == null) return "no NPC subject in the world";
            int tries = 0;
            ActiveDreamNode p = null;
            DreamNodeInstance inst = WnlFindInstance(delegate (DreamNodeInstance d)
            {
                if (d.SubjectType != DreamNodePrimitive.InputSubjectType.Sim || tries++ > 300) return false;
                try
                {
                    ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, d);
                    if (DreamsAndPromisesManager.IsMLCrisisDream(n)) return false;
                    n.SetSubject(npc);
                    n.PromiseDream();
                    ActiveNodeBase.CheckResult r = n.Test();  // with the subject contactable EA keeps it
                    if (r == ActiveNodeBase.CheckResult.kThrowAway || r == ActiveNodeBase.CheckResult.kNotSupported || !WnlSubjectAwayIf(n, npc)) return false;
                    p = n; return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { return false; }
            });
            if (inst == null || p == null) return "no promisable Sim-subject wish that EA keeps for " + npc.FullName;
            DreamsAndPromisesManager m = W86TestManager(sim);
            ((IList)sDcActive.GetValue(m)).Add(p);
            ((ActiveDreamNode[])sW86MPromise.GetValue(m))[1] = p;
            List<ActiveNodeBase> timeout = new List<ActiveNodeBase>(), done = new List<ActiveNodeBase>();
            bool was = npc.Contactable;
            try
            {
                npc.Contactable = false;
                ((WnlRetestFn)Delegate.CreateDelegate(typeof(WnlRetestFn), m, sWnlRetest))(p, 1, timeout, done);  // bind-ok: EA's concrete RetestNode; Invoke on the hooked method threw TargetException (12-22 load)
            }
            finally { npc.Contactable = was; }
            bool dropped = timeout.Contains(p);
            broken = dropped; fixd = !dropped && !done.Contains(p);
            return "wish " + inst.PrimitiveId + " about " + npc.FullName + " (not contactable for the call): " + (dropped ? "on EA's timeout list (slot lost)" : "kept in its slot");
        }

        // The node would count as away once the subject's Contactable flag is cleared (all other subject tests pass now).
        static bool WnlSubjectAwayIf(ActiveDreamNode n, SimDescription subject)
        {
            bool was = subject.Contactable;
            try { subject.Contactable = false; return WnlSubjectAway(n); }
            finally { subject.Contactable = was; }
        }

        static string WnlForceKill(Sim sim, out bool broken, out bool fixd)
        {
            broken = fixd = false;
            DreamNodeInstance inst = WnlFindInstance(delegate (DreamNodeInstance d) { return d.SatisfyTime == 0f; });
            if (inst == null) return "no wish node with SatisfyTime 0";
            ActiveDreamNode control = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, inst);
            ActiveNodeBase.UpdateStatus rc = control.Update(1f);
            ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, inst);
            n.KillNode();
            ActiveNodeBase.UpdateStatus r = n.Update(1f);
            bool ctl = rc == ActiveNodeBase.UpdateStatus.NoNews;
            broken = ctl && r == ActiveNodeBase.UpdateStatus.NoNews;
            fixd = ctl && r == ActiveNodeBase.UpdateStatus.TimedOut;
            return "wish " + inst.PrimitiveId + " (SatisfyTime 0) killed: Update " + r + "; control (not killed) " + rc;
        }

        static string WnlForceComplete(Sim sim, out bool broken, out bool fixd)
        {
            broken = fixd = false;
            if (sWnlTimeActive == null) return "ActiveDreamNode.mTimeActive not found";
            DreamNodeInstance inst = WnlFindInstance(delegate (DreamNodeInstance d) { return d.SatisfyTime > 0f; });
            if (inst == null) return "no wish node with SatisfyTime > 0";
            ActiveDreamNode control = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, inst);
            sWnlTimeActive.SetValue(control, inst.SatisfyTime + 1f);
            ActiveNodeBase.UpdateStatus rc = control.Update(0f);
            ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, inst);
            sWnlTimeActive.SetValue(n, inst.SatisfyTime + 1f);
            n.SetDebugComplete(ActiveDreamNode.DebugCompleteReasons.kGeneral);  // completed by its event before this Update
            ActiveNodeBase.UpdateStatus r = n.Update(0f);
            bool ctl = rc == ActiveNodeBase.UpdateStatus.TimedOut;
            broken = ctl && r == ActiveNodeBase.UpdateStatus.TimedOut;
            fixd = ctl && r == ActiveNodeBase.UpdateStatus.Completed;
            return "wish " + inst.PrimitiveId + " (SatisfyTime " + inst.SatisfyTime + " h, time past it) complete: Update " + r + "; control (not complete) " + rc;
        }

        static string WnlRows()
        {
            ActiveNodeBase.UpdateStatus N = ActiveNodeBase.UpdateStatus.NoNews, T = ActiveNodeBase.UpdateStatus.TimedOut, C = ActiveNodeBase.UpdateStatus.Completed;
            bool away = WnlAwayRule(true, true, true, true, true, false, true, true, true, true)
                && !WnlAwayRule(true, true, true, true, true, true, true, true, true, true)    // contactable: EA's test
                && !WnlAwayRule(false, true, true, true, true, false, true, true, true, true)  // not promised
                && !WnlAwayRule(true, true, true, false, true, false, true, true, true, true)  // subject not found (deleted)
                && !WnlAwayRule(true, true, true, true, true, false, true, false, true, true)  // dead for good
                && !WnlAwayRule(true, false, true, true, true, false, true, true, true, true)  // owner / install / availability fails first
                && !WnlAwayRule(true, true, true, true, true, false, false, true, true, true); // species mismatch
            bool upd = WnlUpdateRule(N, true, true, false, true, true) == T && WnlUpdateRule(N, true, true, false, false, true) == N
                && WnlUpdateRule(N, false, false, false, true, true) == N && WnlUpdateRule(T, false, false, true, true, true) == C
                && WnlUpdateRule(T, false, false, true, true, false) == T && WnlUpdateRule(T, true, false, true, true, true) == T
                && WnlUpdateRule(T, false, false, false, true, true) == T;
            return "wishnodelife check: rows=" + (away && upd) + " (away " + away + ", update " + upd + "); hooks: RetestNode " + (sWnlRetest != null)
                + ", mTimeActive " + (sWnlTimeActive != null) + "; " + WnlCounters();
        }
    }
}
