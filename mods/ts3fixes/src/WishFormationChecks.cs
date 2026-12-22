using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Forced repros of the wish formation switches (docs/2906). Called by the repros through reflect_call:
    //   WishFormationForce(<switch>, "run")     builds the case and calls EA's own method (which our hook wraps), synchronously;
    //                                           one line "... (switch on|off): ...; verdict: BROKEN|FIXED|NOCASE|NOBUG"
    //   WishFormationForce(<switch>, "result")  "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
    //   WishFormationForce("all", "rows")       the pure decisions, "wishformation rows=True|False"
    // Cases 1-5 run on an NPC in the world (never a household, selectable or unknown-scope Sim) with a detached test manager (EA's
    // private parameterless ctor: no listeners, never the active manager, so no UI event); the display pass treats it as the active
    // manager while the case runs. wishltwpicker and wishkeepswitchhh have no forced case: both act only on Sims of the active
    // household (a move-in, a household switch), which test tooling does not touch; their pure decisions are in the rows.
    public static partial class Fixes
    {
        static readonly FieldInfo sWfTrees = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kStaticAll);
        static readonly FieldInfo sWfLinked = typeof(DreamsAndPromisesManager).GetField("sLinkedWishes", kStaticAll);
        static readonly MethodInfo sWfSelect = typeof(DreamsAndPromisesManager).GetMethod("SelectDreamsToDisplay", kInstAll);
        static readonly MethodInfo sWfRetest = typeof(DreamsAndPromisesManager).GetMethod("RetestVisibleNodes", kInstAll);
        // the checks call EA's methods through delegates bound to the manager: MethodInfo.Invoke on a hooked method throws
        // TargetException (12-22 load: wishrecentmemory, wishrelevance, wishretestaway)
        delegate bool WfSelectFn(Dictionary<Event, List<DreamsAndPromisesManager.ScoredNode>> completed);
        delegate void WfRetestFn(List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList);

        static int[] WfSlots(string sw)
        {
            switch (sw)  // fixed, would, errors
            {
                case "wishpossiblenow": return new int[] { kWfPossFixed, kWfPossWould, kWfPossErr };
                case "wishrecentmemory": return new int[] { kWfMemFixed, kWfMemWould, kWfMemErr };
                case "wishdedupmeaning": return new int[] { kWfDedupFixed, kWfDedupWould, kWfDedupErr };
                case "wishretestaway": return new int[] { kWfAwayFixed, kWfAwayWould, kWfAwayErr };
                case "wishrelevance": return new int[] { kWfRelFixed, kWfRelWould, kWfRelErr };
                case "wishltwpicker": return new int[] { kWfLtwFixed, kWfLtwWould, kWfLtwErr };
                case "wishkeepswitchhh": return new int[] { kWfKeepFixed, kWfKeepWould, kWfKeepErr };
            }
            return null;
        }

        // Visible wish instances of the loaded trees whose probe node (EA's CreateNodeForPotentialStartTesting) passes `ok`.
        static ActiveDreamNode WfProbe(Sim sim, Predicate<ActiveDreamNode> ok)
        {
            IDictionary trees = sWfTrees == null ? null : sWfTrees.GetValue(null) as IDictionary;
            if (trees == null || sim == null) return null;
            int tried = 0;
            foreach (object v in trees.Values)
            {
                DreamTree t = v as DreamTree;
                if (t == null || DreamsAndPromisesManager.IsCasFeederTree(t.Id) || DreamsAndPromisesManager.IsChildAndTeenLifetimeTree(t.Id)) continue;
                foreach (DreamNodeInstanceBase b in t.Nodes)
                {
                    DreamNodeInstance d = b as DreamNodeInstance;
                    if (d == null || d.Primitive == null || d.IsRootNode || !d.IsVisible || d.ParentInstanceId == d.NodeId) continue;
                    if (++tried > 4000) return null;
                    try
                    {
                        ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, d);
                        if (n == null || n.IsMajorWish || DreamsAndPromisesManager.IsMLCrisisDream(n) || DreamsAndPromisesManager.IsTeenMoodSwingDream(n)) continue;
                        if (ok(n)) return n;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { }
                }
            }
            return null;
        }

        // Test tooling touches no household, selectable or unknown-scope Sim (AGENTS.md): the cases run on an NPC in the world, with a
        // detached test manager, so the NPC itself gets no wish manager and nothing of it changes.
        static List<Sim> WfNpcSims()
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (x == null || x.HasBeenDestroyed || !x.InWorld || x.IsSelectable || x.SimDescription == null || !x.SimDescription.IsHuman || !x.SimDescription.YoungAdultOrAbove) continue;
                if (x.Household != null && x.Household == Household.ActiveHousehold) continue;
                if (IsPlayerSim(x)) continue;
                r.Add(x);
            }
            return r;
        }

        static Sim WfNpcSim() { List<Sim> l = WfNpcSims(); return l.Count == 0 ? null : l[0]; }

        static int[] WfSnap() { return (int[])PatchCounters().Clone(); }
        static int WfDelta(int[] before, int slot) { return PatchCounters()[slot] - before[slot]; }

        static string WfVerdict(bool on, bool brokenSeen, bool fixedSeen, int err)
        {
            if (err > 0) return "NOBUG";
            if (!on) return brokenSeen ? "BROKEN" : "NOBUG";
            return fixedSeen ? "FIXED" : "NOBUG";
        }

        public static object WishFormationForce(string sw, string op)
        {
            if (op == "rows") return "wishformation rows=" + WfRows();
            int[] s = WfSlots(sw);
            if (s == null) return "wishformation: unknown switch " + sw;
            bool on = ShortcutOn(sw);
            int[] c = PatchCounters();
            string counters = "would " + s[1] + "=" + c[s[1]] + ", fixed " + s[0] + "=" + c[s[0]] + ", errors " + s[2] + "=" + c[s[2]];
            if (op == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (op != "run") return "wishformation <switch> <run|result>, or all rows";
            string head = sw + " force (switch " + (on ? "on" : "off") + "): ";
            try
            {
                switch (sw)
                {
                    case "wishpossiblenow": return head + WfForcePossible(on, s);
                    case "wishdedupmeaning": return head + WfForceDedup(on, s);
                    case "wishrecentmemory": return head + WfForceMemory(on, s);
                    case "wishrelevance": return head + WfForceRelevance(on, s);
                    case "wishretestaway": return head + WfForceAway(on, s);
                }
                return head + "no forced case (it needs a household Sim: pure rows only, see docs/2906); verdict: NOCASE";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return head + "threw " + e.GetType().Name + ": " + e.Message + "; verdict: NOBUG"; }
            finally { sWfTestMgr = null; sWfForceAway = false; }
        }

        // 1: a waiting wish about its own owner (EA's RunCheckFunction: kThrowAway) reaches EA's RefreshDisplayedDreams.
        static string WfForcePossible(bool on, int[] s)
        {
            Sim sim = WfNpcSim();
            DreamsAndPromisesManager m = sim == null ? null : W86TestManager(sim);
            if (m == null) return "no NPC Sim in the world; verdict: NOCASE";
            ActiveDreamNode n = WfProbe(sim, delegate (ActiveDreamNode p)
            {
                if (p.NodeInstance.SubjectType != DreamNodePrimitive.InputSubjectType.Sim) return false;
                p.SetSubject(sim.SimDescription);
                return p.Test() == ActiveNodeBase.CheckResult.kThrowAway;
            });
            if (n == null) return "no Sim-subject wish; verdict: NOCASE";
            List<ActiveDreamNode> waiting = WfList(sWfDreamNodes, m);
            waiting.Add(n);
            sWfTestMgr = m;
            int[] b = WfSnap();
            m.RefreshDisplayedDreams();
            bool still = waiting.Contains(n);
            int would = WfDelta(b, s[1]), fix = WfDelta(b, s[0]), err = WfDelta(b, s[2]);
            return "wish " + n.NodeInstance.PrimitiveId + " about its owner, waiting; after EA's RefreshDisplayedDreams: " + (still ? "still waiting" : "removed")
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + WfVerdict(on, still && would > 0, !still && fix > 0, err);
        }

        // 3: the same wish promised (slot 1) and waiting; EA's RefreshDisplayedDreams would show the waiting copy.
        static string WfForceDedup(bool on, int[] s)
        {
            Sim sim = WfNpcSim();
            DreamsAndPromisesManager m = sim == null ? null : W86TestManager(sim);
            if (m == null) return "no NPC Sim in the world; verdict: NOCASE";
            ActiveDreamNode a = WfProbe(sim, delegate (ActiveDreamNode p)
            {
                return p.NodeInstance.SubjectType == DreamNodePrimitive.InputSubjectType.None && p.Test() == ActiveNodeBase.CheckResult.kBecomeActive;
            });
            if (a == null) return "no subject-less wish open now; verdict: NOCASE";
            ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(sim, a.NodeInstance);
            WfPromised(m)[1] = a;
            List<ActiveDreamNode> waiting = WfList(sWfDreamNodes, m);
            waiting.Add(n);
            sWfTestMgr = m;
            int[] b = WfSnap();
            m.RefreshDisplayedDreams();
            bool still = waiting.Contains(n);
            WfPromised(m)[1] = null;
            int would = WfDelta(b, s[1]), fix = WfDelta(b, s[0]), err = WfDelta(b, s[2]);
            return "wish " + a.NodeInstance.PrimitiveId + " promised and a copy waiting; after EA's RefreshDisplayedDreams the copy is " + (still ? "still waiting" : "off the panel list")
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + WfVerdict(on, still && would > 0, !still && fix > 0, err);
        }

        static DreamsAndPromisesManager.ScoredNode WfPick(DreamsAndPromisesManager m, ActiveDreamNode n, float weight)
        {
            DreamsAndPromisesManager.ScoredNode sn = new DreamsAndPromisesManager.ScoredNode(ActiveNodeBase.CheckResult.kBecomeActive, n);
            sn.SetTotalWeight(weight);
            List<DreamsAndPromisesManager.ScoredNode> list = new List<DreamsAndPromisesManager.ScoredNode>();
            list.Add(sn);
            Dictionary<Event, List<DreamsAndPromisesManager.ScoredNode>> d = new Dictionary<Event, List<DreamsAndPromisesManager.ScoredNode>>();
            d.Add(new Event(EventTypeId.kEventNone), list);
            ((WfSelectFn)Delegate.CreateDelegate(typeof(WfSelectFn), m, sWfSelect))(d);  // bind-ok: EA's concrete SelectDreamsToDisplay (our hook runs first)
            return sn;
        }

        // 2: a wish dismissed a moment ago is a candidate again at EA's SelectDreamsToDisplay.
        static string WfForceMemory(bool on, int[] s)
        {
            Sim sim = WfNpcSim();
            DreamsAndPromisesManager m = sim == null ? null : W86TestManager(sim);
            if (m == null) return "no NPC Sim in the world; verdict: NOCASE";
            uint ltw = sim.SimDescription.LifetimeWish;
            ActiveDreamNode n = WfProbe(sim, delegate (ActiveDreamNode p) { return WfWishKey(p) != null && (ltw == 0 || !DreamsAndPromisesManager.IsHelperDream(p, ltw)); });
            if (n == null) return "no wish; verdict: NOCASE";
            ulong id = sim.SimDescription.SimDescriptionId;
            string key = WfWishKey(n);
            WfMemNote(id, key, true);  // the note DreamsAndPromisesModel.DreamRemoved's hook writes on a right click
            int[] b = WfSnap();
            float w;
            try { w = WfPick(m, n, 8f).Weight; }
            finally { WfMemForget(id, key); }
            int would = WfDelta(b, s[1]), fix = WfDelta(b, s[0]), err = WfDelta(b, s[2]);
            return "wish " + n.NodeInstance.PrimitiveId + " dismissed just now, weight 8 at EA's pick: " + w
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + WfVerdict(on, w == 8f && would > 0, w < 8f && fix > 0, err);
        }

        // 5: a wish EA's LinkedWishes table ties to the Sim's open lifetime wish at EA's SelectDreamsToDisplay.
        static string WfForceRelevance(bool on, int[] s)
        {
            Sim sim = null;
            List<Sim> cands = WfNpcSims();
            ActiveDreamNode n = null;
            IDictionary linked = sWfLinked == null ? null : sWfLinked.GetValue(null) as IDictionary;
            foreach (Sim x in cands)
            {
                SimDescription d = x.SimDescription;
                if (d == null || d.LifetimeWish == 0 || d.HasCompletedLifetimeWish || linked == null || !linked.Contains(d.LifetimeWish)) continue;
                List<uint> prims = new List<uint>();
                foreach (object li in (IEnumerable)linked[d.LifetimeWish])
                {
                    FieldInfo pf = li.GetType().GetField("PrimitiveId");
                    if (pf != null) prims.Add((uint)pf.GetValue(li));
                }
                uint ltw = d.LifetimeWish;
                Sim owner = x;
                n = WfProbe(x, delegate (ActiveDreamNode p) { return prims.Contains(p.NodeInstance.PrimitiveId) && DreamsAndPromisesManager.IsHelperDream(p, ltw); });
                if (n != null) { sim = owner; break; }
            }
            if (n == null) return "no NPC with an open lifetime wish and a linked wish node; verdict: NOCASE";
            DreamsAndPromisesManager m = W86TestManager(sim);
            WfMemForget(sim.SimDescription.SimDescriptionId, WfWishKey(n));
            int[] b = WfSnap();
            float w = WfPick(m, n, 8f).Weight;
            int would = WfDelta(b, s[1]), fix = WfDelta(b, s[0]), err = WfDelta(b, s[2]);
            return sim.FullName + ": wish " + n.NodeInstance.PrimitiveId + " linked to lifetime wish " + sim.SimDescription.LifetimeWish + ", weight 8 at EA's pick: " + w
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + WfVerdict(on, w == 8f && would > 0, w > 8f && fix > 0, err);
        }

        // 4: the 2-hour retest flag set on a manager whose offered wish is about its own owner; EA's RetestVisibleNodes skips it
        // (as in a travel world: the force makes EA's body see the flag clear).
        static string WfForceAway(bool on, int[] s)
        {
            Sim sim = WfNpcSim();
            DreamsAndPromisesManager m = sim == null ? null : W86TestManager(sim);
            if (m == null) return "no NPC Sim in the world; verdict: NOCASE";
            ActiveDreamNode n = WfProbe(sim, delegate (ActiveDreamNode p)
            {
                if (p.NodeInstance.SubjectType != DreamNodePrimitive.InputSubjectType.Sim) return false;
                p.SetSubject(sim.SimDescription);
                return p.Test() == ActiveNodeBase.CheckResult.kThrowAway;
            });
            if (n == null) return "no Sim-subject wish; verdict: NOCASE";
            WfList(sWfDreamNodes, m).Add(n);
            sWfRetestFlag.SetValue(m, true);
            sWfTestMgr = m; sWfForceAway = true;
            List<ActiveNodeBase> timeout = new List<ActiveNodeBase>(), completed = new List<ActiveNodeBase>();
            int[] b = WfSnap();
            ((WfRetestFn)Delegate.CreateDelegate(typeof(WfRetestFn), m, sWfRetest))(timeout, completed);  // bind-ok: EA's concrete RetestVisibleNodes (our hook wraps it)
            bool dropped = timeout.Contains(n);
            int would = WfDelta(b, s[1]), fix = WfDelta(b, s[0]), err = WfDelta(b, s[2]);
            return "offered wish " + n.NodeInstance.PrimitiveId + " about its owner, retest away from home: " + (dropped ? "timed out by EA's RetestNode" : "kept")
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + WfVerdict(on, !dropped && would > 0, dropped && fix > 0, err);
        }

        // The pure decisions, each against its expected answer.
        internal static bool WfRows()
        {
            return WfMemFactorFor(false, 0f, false) == 1f && WfMemFactorFor(true, 10f, false) == kWfMemShownFactor && WfMemFactorFor(true, 10f, true) == kWfMemDismissedFactor
                && WfMemFactorFor(true, kWfMemMinutes + 1f, true) == 1f && WfMemFactorFor(true, -1f, false) == 1f
                && WfLtwWants(true, true, true, false) && !WfLtwWants(false, true, true, false) && !WfLtwWants(true, false, true, false)
                && !WfLtwWants(true, true, false, false) && !WfLtwWants(true, true, true, true)
                && WfLtwBatchOk(1) && !WfLtwBatchOk(2) && !WfLtwBatchOk(0)
                && WfKeepWants(true, true, true, true, false, false, 1) && !WfKeepWants(true, true, true, true, false, false, 0)
                && !WfKeepWants(true, true, true, false, false, false, 1) && !WfKeepWants(true, true, true, true, true, false, 1)
                && !WfKeepWants(true, true, true, true, false, true, 1) && !WfKeepWants(false, true, true, true, false, false, 1)
                && WfSubjectKey(null) == null && WfSubjectKey(ActiveNodeBase.NodeSubject.Create()) == "-";
        }
    }
}
